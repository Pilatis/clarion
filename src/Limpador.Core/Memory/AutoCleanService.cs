namespace Limpador.Core.Memory;

/// <summary>
/// Liga o monitor à limpeza: a cada leitura avalia a política e, se for a hora,
/// dispara a limpeza em segundo plano.
/// </summary>
public sealed class AutoCleanService : IDisposable
{
    private readonly MemoryMonitor _monitor;
    private readonly MemoryCleaner _cleaner;
    private readonly TimeProvider _timeProvider;
    private DateTimeOffset _startedAt;

    public AutoCleanService(MemoryMonitor monitor, MemoryCleaner cleaner, TimeProvider timeProvider)
    {
        _monitor = monitor;
        _cleaner = cleaner;
        _timeProvider = timeProvider;
        _startedAt = timeProvider.GetUtcNow();
        _monitor.SampleTaken += OnSample;
    }

    /// <summary>Disparado quando uma limpeza automática termina.</summary>
    public event EventHandler<MemoryCleanResult>? Cleaned;

    public AutoCleanPolicy Policy { get; set; } = new();

    public MemoryCleanTargets Targets { get; set; } = MemoryCleanTargets.WorkingSets;

    public IReadOnlyCollection<string> ExcludedProcesses { get; set; } = [];

    /// <summary>A última tarefa de limpeza automática iniciada (útil para testes).</summary>
    internal Task? PendingClean { get; private set; }

    public void ResetSchedule() => _startedAt = _timeProvider.GetUtcNow();

    private void OnSample(object? sender, MemorySnapshot snapshot)
    {
        if (PendingClean is { IsCompleted: false })
        {
            return;
        }

        // Para a agenda, a primeira referência é quando o serviço começou.
        var reason = Policy.Evaluate(snapshot, _cleaner.LastCleanAt, _startedAt);
        if (reason is null)
        {
            return;
        }

        PendingClean = RunAsync(reason.Value);
    }

    private async Task RunAsync(AutoCleanReason reason)
    {
        var result = await _cleaner.CleanAsync(Targets, ExcludedProcesses, reason);
        if (result is not null)
        {
            Cleaned?.Invoke(this, result);
        }
    }

    public void Dispose() => _monitor.SampleTaken -= OnSample;
}
