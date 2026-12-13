namespace Limpador.Core.Memory;

/// <summary>Resultado de uma limpeza de memória, com o antes e o depois medidos.</summary>
public sealed record MemoryCleanResult(
    MemorySnapshot Before,
    MemorySnapshot After,
    OptimizerResult Details,
    AutoCleanReason Reason)
{
    /// <summary>Memória liberada de fato. Zero se o uso subiu durante a limpeza.</summary>
    public ulong FreedBytes => After.AvailableBytes > Before.AvailableBytes ? After.AvailableBytes - Before.AvailableBytes : 0;
}

/// <summary>Roda a limpeza de memória e mede o resultado real.</summary>
public sealed class MemoryCleaner(IMemoryInfo memoryInfo, IMemoryOptimizer optimizer, TimeProvider timeProvider) : IDisposable
{
    private readonly SemaphoreSlim _running = new(1, 1);

    public DateTimeOffset? LastCleanAt { get; private set; }

    /// <summary>Executa a limpeza. Retorna null se outra limpeza já estiver em andamento.</summary>
    public async Task<MemoryCleanResult?> CleanAsync(
        MemoryCleanTargets targets,
        IReadOnlyCollection<string> excludedProcesses,
        AutoCleanReason reason,
        CancellationToken cancellationToken = default)
    {
        if (!await _running.WaitAsync(0, cancellationToken))
        {
            return null;
        }

        try
        {
            return await Task.Run(
                () =>
                {
                    var before = Snapshot();
                    var details = optimizer.Optimize(targets, excludedProcesses);
                    var after = Snapshot();
                    LastCleanAt = after.Timestamp;
                    return new MemoryCleanResult(before, after, details, reason);
                },
                cancellationToken);
        }
        finally
        {
            _running.Release();
        }
    }

    private MemorySnapshot Snapshot()
    {
        var (total, available) = memoryInfo.Read();
        return new MemorySnapshot(timeProvider.GetUtcNow(), total, available);
    }

    public void Dispose() => _running.Dispose();
}
