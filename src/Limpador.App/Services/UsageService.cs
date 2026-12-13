using System.Windows.Threading;
using Limpador.Core.Processes;

namespace Limpador.App.Services;

/// <summary>Uma leitura completa: CPU total e uso por programa.</summary>
public sealed record UsageSnapshot(double CpuPercent, int ProcessCount, IReadOnlyList<AppUsage> Apps);

/// <summary>
/// Lê CPU e processos a cada 2 segundos, fora da thread da interface. Só roda enquanto
/// alguma tela pediu (<see cref="Start"/>/<see cref="Stop"/>), para não gastar CPU à toa.
/// </summary>
public sealed class UsageService : IDisposable
{
    private readonly ProcessUsageTracker _tracker;
    private readonly CpuMeter _cpu;
    private readonly DispatcherTimer _timer;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _users;

    public UsageService(ProcessUsageTracker tracker, CpuMeter cpu)
    {
        _tracker = tracker;
        _cpu = cpu;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += async (_, _) => await RefreshAsync();
    }

    public event EventHandler<UsageSnapshot>? Updated;

    public void Start()
    {
        if (_users++ == 0)
        {
            _timer.Start();
            _ = RefreshAsync();
        }
    }

    public void Stop()
    {
        if (_users > 0 && --_users == 0)
        {
            _timer.Stop();
        }
    }

    private async Task RefreshAsync()
    {
        if (!await _gate.WaitAsync(0))
        {
            return; // a leitura anterior ainda não terminou
        }

        try
        {
            var snapshot = await Task.Run(() =>
            {
                var cpu = _cpu.Sample();
                var apps = _tracker.Sample();
                return new UsageSnapshot(cpu, _tracker.LastProcessCount, apps);
            });
            Updated?.Invoke(this, snapshot);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        _gate.Dispose();
    }
}
