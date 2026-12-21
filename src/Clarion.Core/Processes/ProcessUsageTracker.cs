namespace Clarion.Core.Processes;

/// <summary>
/// Mede quanto cada programa usa de memória e CPU. A CPU é calculada pela diferença de
/// tempo de processador entre duas leituras, dividida pelo tempo que passou e pelo número
/// de núcleos, como o Gerenciador de Tarefas faz.
/// </summary>
public sealed class ProcessUsageTracker
{
    private static readonly HashSet<string> s_ignored = new(StringComparer.OrdinalIgnoreCase) { "Idle" };

    private readonly IProcessSource _source;
    private readonly TimeProvider _time;
    private readonly int _processorCount;
    private Dictionary<int, ProcessSample> _previous = [];
    private long _previousTimestamp;

    public ProcessUsageTracker(IProcessSource source, TimeProvider time, int? processorCount = null)
    {
        _source = source;
        _time = time;
        _processorCount = Math.Max(1, processorCount ?? Environment.ProcessorCount);
    }

    /// <summary>Quantos processos havia na última leitura.</summary>
    public int LastProcessCount { get; private set; }

    /// <summary>Lê os processos agora e devolve o uso por programa, do maior consumo de memória para o menor.</summary>
    public IReadOnlyList<AppUsage> Sample()
    {
        var now = _time.GetTimestamp();
        var samples = _source.Capture().Where(s => s.Id != 0 && !s_ignored.Contains(s.Name)).ToList();
        var elapsed = _previousTimestamp == 0 ? TimeSpan.Zero : _time.GetElapsedTime(_previousTimestamp, now);
        var capacity = elapsed.TotalMilliseconds * _processorCount;

        var usage = samples
            .GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var cpuMilliseconds = group.Sum(s => CpuDelta(s).TotalMilliseconds);
                var cpu = capacity <= 0 ? 0 : Math.Clamp(cpuMilliseconds / capacity * 100, 0, 100);
                return new AppUsage(
                    group.First().Name,
                    group.Select(s => s.Path).FirstOrDefault(p => !string.IsNullOrEmpty(p)),
                    group.Count(),
                    group.Sum(s => s.WorkingSetBytes),
                    cpu,
                    CpuKnown: group.Any(s => s.TotalProcessorTime is not null));
            })
            .OrderByDescending(u => u.WorkingSetBytes)
            .ToList();

        _previous = samples.GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
        _previousTimestamp = now;
        LastProcessCount = samples.Count;
        return usage;
    }

    private TimeSpan CpuDelta(ProcessSample sample)
    {
        // Um id reaproveitado por outro programa não conta como continuação.
        if (!_previous.TryGetValue(sample.Id, out var before) || !string.Equals(before.Name, sample.Name, StringComparison.OrdinalIgnoreCase))
        {
            return TimeSpan.Zero;
        }

        if (sample.TotalProcessorTime is not { } now || before.TotalProcessorTime is not { } then)
        {
            return TimeSpan.Zero;
        }

        var delta = now - then;
        return delta < TimeSpan.Zero ? TimeSpan.Zero : delta;
    }
}
