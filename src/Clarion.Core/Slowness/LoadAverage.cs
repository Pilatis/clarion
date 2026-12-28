using Clarion.Core.Processes;

namespace Clarion.Core.Slowness;

/// <summary>
/// Junta várias leituras do processador numa média. Um pico de um segundo é normal; o que deixa o
/// PC lento é o que continua alto a medição inteira.
/// </summary>
public sealed class LoadAverage
{
    private readonly Dictionary<string, double> _cpu = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<AppUsage> _last = [];
    private double _total;

    /// <summary>Quantas leituras entraram na média.</summary>
    public int Count { get; private set; }

    public double CpuPercent => Count == 0 ? 0 : _total / Count;

    public void Add(double cpuPercent, IReadOnlyList<AppUsage> apps)
    {
        ArgumentNullException.ThrowIfNull(apps);
        Count++;
        _total += cpuPercent;
        _last = apps;
        foreach (var app in apps)
        {
            _cpu[app.Name] = _cpu.GetValueOrDefault(app.Name) + app.CpuPercent;
        }
    }

    /// <summary>Os programas ainda abertos na última leitura, com a CPU média de todas.</summary>
    public IReadOnlyList<AppUsage> Programs() =>
        [.. _last.Select(app => app with { CpuPercent = _cpu[app.Name] / Count })];
}
