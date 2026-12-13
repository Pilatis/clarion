namespace Limpador.Core.Cleaning;

/// <summary>Um lugar que uma categoria de limpeza analisa.</summary>
public abstract record ScanTarget;

/// <summary>
/// Arquivos dentro de uma pasta. Só arquivos mais antigos que <see cref="MinimumAge"/>
/// entram, para não apagar o que um programa acabou de criar.
/// </summary>
public sealed record DirectoryTarget(
    string Path,
    string SearchPattern = "*",
    bool Recursive = true,
    TimeSpan MinimumAge = default,
    bool RemoveEmptySubdirectories = true) : ScanTarget;

/// <summary>Um arquivo específico, como o banco de histórico de um navegador.</summary>
public sealed record FileTarget(string Path) : ScanTarget;

/// <summary>A Lixeira do Windows, tratada pela API do shell.</summary>
public sealed record RecycleBinTarget : ScanTarget;
