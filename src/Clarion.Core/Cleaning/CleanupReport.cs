using Clarion.Core.IO;

namespace Clarion.Core.Cleaning;

/// <summary>Arquivo que não foi apagado e o motivo.</summary>
public sealed record SkippedFile(string Path, DeleteOutcome Reason);

/// <summary>Resultado da limpeza de uma categoria.</summary>
public sealed record CategoryCleanupResult(
    CleanupCategory Category,
    long FreedBytes,
    long DeletedItems,
    IReadOnlyList<SkippedFile> Skipped,
    string? SkippedReason = null);

/// <summary>Resultado de toda a limpeza.</summary>
public sealed record CleanupReport(IReadOnlyList<CategoryCleanupResult> Categories, TimeSpan Duration)
{
    /// <summary>A pessoa cancelou antes do fim: parte do que foi confirmado continua no disco.</summary>
    public bool Interrupted { get; init; }

    public long FreedBytes => Categories.Sum(c => c.FreedBytes);

    public long DeletedItems => Categories.Sum(c => c.DeletedItems);

    public int SkippedCount => Categories.Sum(c => c.Skipped.Count);
}

/// <summary>Progresso da limpeza.</summary>
public readonly record struct CleanupProgress(long ProcessedItems, long TotalItems, string CurrentCategory);
