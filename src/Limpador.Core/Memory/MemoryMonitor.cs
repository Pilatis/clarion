namespace Limpador.Core.Memory;

/// <summary>
/// Lê a memória em intervalos fixos e guarda as últimas leituras para o gráfico.
/// </summary>
public sealed class MemoryMonitor : IDisposable
{
    private readonly IMemoryInfo _memoryInfo;
    private readonly TimeProvider _timeProvider;
    private readonly Queue<MemorySnapshot> _history;
    private readonly Lock _gate = new();
    private ITimer? _timer;

    public MemoryMonitor(IMemoryInfo memoryInfo, TimeProvider timeProvider, TimeSpan interval, int historySize = 60)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(historySize, 1);
        _memoryInfo = memoryInfo;
        _timeProvider = timeProvider;
        Interval = interval;
        HistorySize = historySize;
        _history = new Queue<MemorySnapshot>(historySize);
    }

    /// <summary>Disparado a cada nova leitura, fora da thread da interface.</summary>
    public event EventHandler<MemorySnapshot>? SampleTaken;

    public TimeSpan Interval { get; }

    public int HistorySize { get; }

    public MemorySnapshot? Latest { get; private set; }

    public bool IsRunning => _timer is not null;

    public IReadOnlyList<MemorySnapshot> History
    {
        get
        {
            lock (_gate)
            {
                return [.. _history];
            }
        }
    }

    public void Start()
    {
        if (_timer is not null)
        {
            return;
        }

        _timer = _timeProvider.CreateTimer(_ => Sample(), null, TimeSpan.Zero, Interval);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    /// <summary>Faz uma leitura imediata, além das automáticas.</summary>
    public MemorySnapshot Sample()
    {
        var (total, available) = _memoryInfo.Read();
        var snapshot = new MemorySnapshot(_timeProvider.GetUtcNow(), total, available);

        lock (_gate)
        {
            if (_history.Count == HistorySize)
            {
                _history.Dequeue();
            }

            _history.Enqueue(snapshot);
            Latest = snapshot;
        }

        SampleTaken?.Invoke(this, snapshot);
        return snapshot;
    }

    public void Dispose() => Stop();
}
