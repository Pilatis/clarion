using Limpador.Core.IO;

namespace Limpador.Core.Cleaning;

/// <summary>Arquivo encontrado, ligado à pasta raiz que autorizou sua exclusão.</summary>
public sealed record ScannedFile(FileEntry File, string AuthorizedRoot);

/// <summary>Resultado da análise de uma categoria.</summary>
public sealed record CategoryScanResult
{
    public required CleanupCategory Category { get; init; }

    public IReadOnlyList<ScannedFile> Files { get; init; } = [];

    /// <summary>Pastas raiz em que subpastas vazias podem ser removidas depois da limpeza.</summary>
    public IReadOnlyList<string> DirectoryRoots { get; init; } = [];

    public RecycleBinInfo? RecycleBin { get; init; }

    /// <summary>Processos abertos que impedem a limpeza desta categoria.</summary>
    public IReadOnlyList<string> RunningBlockers { get; init; } = [];

    /// <summary>A categoria precisa de administrador e o app não está elevado.</summary>
    public bool NeedsElevation { get; init; }

    public long TotalBytes => Files.Sum(f => f.File.Length) + (RecycleBin?.SizeBytes ?? 0);

    public long ItemCount => Files.Count + (RecycleBin?.ItemCount ?? 0);

    public bool CanClean => RunningBlockers.Count == 0 && !NeedsElevation && ItemCount > 0;
}

/// <summary>Progresso da análise, para a barra da interface.</summary>
public readonly record struct ScanProgress(int CompletedCategories, int TotalCategories, string CurrentCategory);
