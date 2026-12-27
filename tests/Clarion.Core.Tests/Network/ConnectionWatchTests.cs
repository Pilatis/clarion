using Clarion.Core.Network;

namespace Clarion.Core.Tests.Network;

public class ConnectionWatchTests
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 26, 11, 6, 0, TimeSpan.FromHours(-3));

    private readonly ConnectionWatch _watch = new();

    private static ConnectionGlance Ok(double seconds, double ping = 20) => new(s_start.AddSeconds(seconds), true, true, true, true, ping);

    private static ConnectionGlance Fail(double seconds, bool link = true, bool router = true) =>
        new(s_start.AddSeconds(seconds), link, link, router && link, false, null);

    private ConnectionDrop? Feed(params ConnectionGlance[] glances)
    {
        ConnectionDrop? drop = null;
        foreach (var glance in glances)
        {
            drop = _watch.Add(glance) ?? drop;
        }

        return drop;
    }

    [Fact]
    public void Drop_is_reported_when_it_ends_with_start_length_and_cause()
    {
        Assert.Null(Feed(Ok(0), Fail(5), Fail(7), Fail(9)));
        Assert.True(_watch.IsDown);

        Assert.Equal(new ConnectionDrop(s_start.AddSeconds(5), TimeSpan.FromSeconds(20), DropCause.Operator), Feed(Ok(25)));
        Assert.False(_watch.IsDown);
    }

    [Fact]
    public void Two_failures_are_not_a_drop() => Assert.Null(Feed(Ok(0), Fail(5), Fail(7), Ok(9)));

    [Fact]
    public void Lost_wifi_wins_over_the_silence_that_follows() =>
        Assert.Equal(DropCause.Wifi, Feed(Ok(0), Fail(5), Fail(7, link: false), Fail(9, link: false), Fail(11), Ok(15))!.Cause);

    [Fact]
    public void Router_is_blamed_only_if_it_used_to_answer()
    {
        Assert.Equal(DropCause.Router, Feed(Ok(0), Fail(5, router: false), Fail(7, router: false), Fail(9, router: false), Ok(11))!.Cause);

        var silent = new ConnectionWatch();
        silent.Add(Ok(0) with { RouterReplied = false });
        silent.Add(Fail(5, router: false));
        silent.Add(Fail(7, router: false));
        silent.Add(Fail(9, router: false));
        Assert.Equal(DropCause.Unknown, silent.Add(Ok(11) with { RouterReplied = false })!.Cause);
    }

    [Fact]
    public void Sleeping_pc_is_not_a_drop()
    {
        Assert.Null(Feed(Ok(0), Fail(3600), Fail(3602), Fail(3604), Fail(3606), Ok(3608)));
        Assert.Null(Feed(Fail(3610), Fail(3612), Fail(3614), Ok(9000)));
    }

    [Fact]
    public void Starting_without_internet_is_not_a_drop() => Assert.Null(Feed(Fail(0), Fail(2), Fail(4), Ok(6)));

    [Fact]
    public void Baseline_follows_the_calm_ping_and_flags_spikes()
    {
        for (var i = 0; i < 20; i++)
        {
            _watch.Add(Ok(i * 5, 20));
        }

        _watch.Add(Ok(100, 300));

        Assert.InRange(_watch.BaselinePing!.Value, 20, 24);
        Assert.True(_watch.IsSpike(140));
        Assert.False(_watch.IsSpike(60));
    }

    [Fact]
    public void Hours_keep_average_spikes_and_drops()
    {
        var history = new ConnectionHistory();
        for (var i = 0; i < 40; i++)
        {
            history = history.AddPing(s_start.AddMinutes(i), i % 10 == 0 ? 200 : 20, spike: i % 10 == 0);
        }

        history = history.AddDrop(new ConnectionDrop(s_start.AddMinutes(2), TimeSpan.FromSeconds(30), DropCause.Operator));

        var hour = Assert.Single(history.Hours);
        Assert.Equal(40, hour.Samples);
        Assert.Equal(38, hour.AveragePing, 5);
        Assert.True(hour.Unstable);
        Assert.Equal(1, hour.Drops);
    }

    [Fact]
    public void Last_day_has_24_hours_with_gaps_and_old_data_leaves()
    {
        var history = new ConnectionHistory().AddPing(s_start.AddDays(-3), 20, false).AddPing(s_start.AddHours(-2), 20, false).AddPing(s_start, 20, false);

        var day = history.LastDay(s_start);

        Assert.Equal(24, day.Count);
        Assert.Equal(2, day.Count(d => d.Reading is not null));
        Assert.Equal(11, day[^1].Hour.Hour);
        Assert.Equal(2, history.Hours.Count);
    }

    [Fact]
    public void Old_drops_leave_after_30_days()
    {
        var history = new ConnectionHistory()
            .AddDrop(new ConnectionDrop(s_start.AddDays(-31), TimeSpan.FromSeconds(9), DropCause.Wifi))
            .AddDrop(new ConnectionDrop(s_start, TimeSpan.FromSeconds(9), DropCause.Wifi));

        Assert.Equal(s_start, Assert.Single(history.Drops).Start);
    }

    [Fact]
    public void Repeated_adjustment_keeps_the_way_back_to_the_original()
    {
        var first = new AdjustmentRecord(Guid.NewGuid(), AdjustmentKind.FastDns, s_start, "wifi", "auto", "", Applied: "google");
        var second = first with { Id = Guid.NewGuid(), Previous = "8.8.8.8", Pending = true, Applied = "cloudflare" };

        var history = new ConnectionHistory().Save(first).Save(second);
        Assert.Equal(2, history.Adjustments.Count);
        Assert.Equal("8.8.8.8", history.Adjustments[0].Previous);

        history = history.Save(second with { Pending = false });
        Assert.Equal("auto", Assert.Single(history.Adjustments).Previous);
    }

    [Fact]
    public void Adjustments_that_can_be_undone_never_leave_the_list()
    {
        var kept = new AdjustmentRecord(Guid.NewGuid(), AdjustmentKind.WifiPower, s_start, "a", "3", "");
        var history = new ConnectionHistory().Save(kept);
        for (var i = 0; i < 100; i++)
        {
            history = history.Save(new AdjustmentRecord(Guid.NewGuid(), AdjustmentKind.Repair, s_start, null, null, ""));
        }

        Assert.Contains(kept, history.Adjustments);
        Assert.InRange(history.Adjustments.Count, 60, 61);
    }

    [Fact]
    public void Store_survives_a_restart_and_a_broken_file()
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "conexao.json");
        var record = new AdjustmentRecord(Guid.NewGuid(), AdjustmentKind.FastDns, s_start, "wifi", "auto", "x", Pending: true);
        new ConnectionStore(file).Update(h => h.Save(record).AddPing(s_start, 20, false).AddDrop(new ConnectionDrop(s_start, TimeSpan.FromSeconds(9), DropCause.Wifi)));

        var read = new ConnectionStore(file).Current;
        Assert.Equal(record, Assert.Single(read.Adjustments));
        Assert.Equal(DropCause.Wifi, Assert.Single(read.Drops).Cause);

        File.WriteAllText(file, "{ quebrado");
        Assert.Empty(new ConnectionStore(file).Current.Adjustments);
        Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
    }
}
