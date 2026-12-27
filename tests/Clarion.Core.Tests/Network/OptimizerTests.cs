using Clarion.Core.Network;

namespace Clarion.Core.Tests.Network;

public class OptimizerTests
{
    private static readonly PingStats s_bad = new(60, 58, 52, 41, 200);
    private static readonly PingStats s_good = new(60, 60, 19, 4, 30);

    private readonly World _world = new();

    private Task<OptimizeResult> Run(CancellationToken token, params INetworkAdjustment[] adjustments) =>
        new Optimizer(_world, _world, r => _world.Saved[r.Id] = r, id => _world.Saved.Remove(id), TimeProvider.System).RunAsync(adjustments, null, token);

    [Fact]
    public async Task Keeps_what_improved_and_records_the_way_back()
    {
        _world.Pings = [s_bad, s_good];
        var result = await Run(default, new Change(_world, AdjustmentKind.PreferFiveGhz));

        var kept = Assert.Single(result.Kept);
        Assert.Equal("antes", kept.Previous);
        Assert.False(kept.Pending);
        Assert.Equal("Oscilação de 41 para 4 ms", kept.Detail);
        Assert.Equal(kept, _world.Saved[kept.Id]);
        Assert.Equal((s_bad, s_good), (result.Before, result.After));
        Assert.Empty(_world.Undone);
    }

    [Fact]
    public async Task Undoes_what_did_not_help()
    {
        _world.Pings = [s_bad, s_bad];
        var result = await Run(default, new Change(_world, AdjustmentKind.WifiPower));

        Assert.Empty(result.Kept);
        Assert.Equal([AdjustmentKind.WifiPower], result.Undone);
        Assert.Equal([AdjustmentKind.WifiPower], _world.Undone);
        Assert.Empty(_world.Saved);
    }

    [Fact]
    public async Task Undoes_when_the_internet_does_not_come_back()
    {
        _world.Pings = [s_bad];
        _world.Online = false;
        var result = await Run(default, new Change(_world, AdjustmentKind.PreferFiveGhz));

        Assert.Empty(result.Kept);
        Assert.Equal([AdjustmentKind.PreferFiveGhz], _world.Undone);
    }

    [Fact]
    public async Task Record_is_saved_as_pending_before_the_change()
    {
        _world.Pings = [s_bad, s_good];
        var seen = false;
        await Run(default, new Change(_world, AdjustmentKind.PreferFiveGhz) { OnApply = () => seen = _world.Saved.Values.Single().Pending });

        Assert.True(seen);
    }

    [Fact]
    public async Task Failed_command_is_still_reverted()
    {
        _world.Pings = [s_bad];
        var result = await Run(default, new Change(_world, AdjustmentKind.PreferFiveGhz) { Works = false });

        Assert.Empty(result.Kept);
        Assert.Equal([AdjustmentKind.PreferFiveGhz], _world.Undone);
    }

    [Fact]
    public async Task Unreadable_state_is_never_touched()
    {
        _world.Pings = [s_bad];
        var applied = false;
        await Run(default, new Change(_world, AdjustmentKind.PreferFiveGhz) { State = null, OnApply = () => applied = true });

        Assert.False(applied);
        Assert.Empty(_world.Undone);
    }

    [Fact]
    public async Task Stopping_undoes_everything_even_what_was_kept()
    {
        using var stop = new CancellationTokenSource();
        _world.Pings = [s_bad, s_good];
        var result = await Run(
            stop.Token,
            new Change(_world, AdjustmentKind.PreferFiveGhz),
            new Change(_world, AdjustmentKind.WifiPower) { OnApply = stop.Cancel });

        Assert.True(result.Cancelled);
        Assert.Equal([AdjustmentKind.WifiPower, AdjustmentKind.PreferFiveGhz], _world.Undone);
        Assert.Empty(_world.Saved);
    }

    [Fact]
    public async Task Undo_that_fails_stays_in_the_list_to_try_again()
    {
        _world.Pings = [s_bad, s_bad];
        _world.UndoWorks = false;
        var result = await Run(default, new Change(_world, AdjustmentKind.WifiPower));

        Assert.True(result.UndoFailed);
        Assert.True(Assert.Single(_world.Saved.Values).CanUndo);
    }

    [Fact]
    public async Task Dns_is_judged_by_its_own_time()
    {
        _world.Pings = [s_good];
        _world.Dns = [34, 11];
        var result = await Run(default, new Change(_world, AdjustmentKind.FastDns) { Goal = AdjustmentGoal.Dns });

        Assert.Equal("Resposta de 34 para 11 ms", Assert.Single(result.Kept).Detail);
        Assert.Equal((34, 11), (result.DnsBefore, result.DnsAfter));
    }

    [Fact]
    public async Task Dns_that_stops_sites_from_opening_is_undone()
    {
        _world.Pings = [s_good];
        _world.Dns = [34, null];
        var result = await Run(default, new Change(_world, AdjustmentKind.FastDns) { Goal = AdjustmentGoal.Dns });

        Assert.Empty(result.Kept);
        Assert.Equal([AdjustmentKind.FastDns], _world.Undone);
    }

    [Fact]
    public void Small_change_is_only_noise()
    {
        Assert.False(Optimizer.Improved(new(60, 60, 10, 1, 20), new(60, 60, 8, 1, 20)));
        Assert.False(Optimizer.Improved(new(60, 60, 100, 10, 200), new(60, 60, 95, 10, 200)));
        Assert.True(Optimizer.Improved(s_bad, s_good));
        Assert.True(Optimizer.Improved(PingStats.Empty, s_bad));
    }

    private sealed class World : IConnectionMeter, IAdjustmentUndo
    {
        public Queue<PingStats> PingQueue { get; private set; } = [];

        public PingStats[] Pings { set => PingQueue = new Queue<PingStats>(value); }

        public double?[] Dns { set => DnsQueue = new Queue<double?>(value); }

        private Queue<double?> DnsQueue { get; set; } = [];

        public bool Online { get; set; } = true;

        public bool UndoWorks { get; set; } = true;

        public Dictionary<Guid, AdjustmentRecord> Saved { get; } = [];

        public List<AdjustmentKind> Undone { get; } = [];

        public Task<PingStats> MeasureAsync(CancellationToken cancellation) => Task.FromResult(PingQueue.Dequeue());

        public Task<double?> MeasureDnsAsync(CancellationToken cancellation) => Task.FromResult(DnsQueue.Dequeue());

        public Task<bool> WaitOnlineAsync(TimeSpan limit, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            return Task.FromResult(Online);
        }

        public Task<bool> UndoAsync(AdjustmentRecord record, CancellationToken cancellation)
        {
            Undone.Add(record.Kind);
            return Task.FromResult(UndoWorks);
        }
    }

    private sealed class Change(World world, AdjustmentKind kind) : INetworkAdjustment
    {
        public World World { get; } = world;

        public AdjustmentKind Kind { get; } = kind;

        public string? AdapterId => "wifi";

        public string? Target => null;

        public AdjustmentGoal Goal { get; init; }

        public string? State { get; init; } = "antes";

        public bool Works { get; init; } = true;

        public Action? OnApply { get; init; }

        public Task<string?> ReadAsync(CancellationToken cancellation) => Task.FromResult(State);

        public Task<bool> ApplyAsync(CancellationToken cancellation)
        {
            OnApply?.Invoke();
            return Task.FromResult(Works);
        }
    }
}
