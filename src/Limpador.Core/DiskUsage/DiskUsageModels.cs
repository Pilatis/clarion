using Limpador.Core.IO;

namespace Limpador.Core.DiskUsage;

/// <summary>Tipo de arquivo, pela extensão, para mostrar o que ocupa o disco.</summary>
public enum FileKind
{
    Video,
    Imagem,
    Audio,
    Instalador,
    Compactado,
    ImagemDeDisco,
    Documento,
    Sistema,
    Outro,
}

/// <summary>Uma pasta com o tamanho somado de tudo que está dentro dela.</summary>
public sealed class FolderUsage(string path, string name, FolderUsage? parent)
{
    private readonly List<FolderUsage> _children = [];

    public string Path { get; } = path;

    public string Name { get; } = name;

    public FolderUsage? Parent { get; } = parent;

    /// <summary>Tamanho total, incluindo subpastas.</summary>
    public long Size { get; internal set; }

    /// <summary>Tamanho só dos arquivos soltos nesta pasta (sem subpastas).</summary>
    public long OwnFilesSize { get; internal set; }

    public long FileCount { get; internal set; }

    /// <summary>Subpastas, da maior para a menor. Pastas muito pequenas são omitidas.</summary>
    public IReadOnlyList<FolderUsage> Children => _children;

    internal void AddChild(FolderUsage child) => _children.Add(child);

    internal void SortAndTrim(long minimumSize)
    {
        _children.RemoveAll(c => c.Size < minimumSize);
        _children.Sort((a, b) => b.Size.CompareTo(a.Size));
        foreach (var child in _children)
        {
            child.SortAndTrim(minimumSize);
        }
    }

    /// <summary>Tira um tamanho desta pasta e de todas acima dela (depois de mandar um arquivo para a Lixeira).</summary>
    public void Subtract(long bytes, bool ownFile)
    {
        if (ownFile)
        {
            OwnFilesSize = Math.Max(0, OwnFilesSize - bytes);
        }

        for (var node = this; node is not null; node = node.Parent)
        {
            node.Size = Math.Max(0, node.Size - bytes);
            node.FileCount = Math.Max(0, node.FileCount - 1);
        }
    }
}

/// <summary>Um arquivo grande encontrado na varredura.</summary>
public sealed record LargeFile(string Path, long Size, DateTime LastWriteTimeUtc, FileKind Kind)
{
    public string Name => PathGuard.FileName(Path);

    public string Folder => PathGuard.ParentOf(Path) ?? string.Empty;
}

/// <summary>Quanto cada tipo de arquivo ocupa no total.</summary>
public sealed record KindUsage(FileKind Kind, long Size, long Count);

/// <summary>Andamento da varredura.</summary>
public sealed record DiskScanProgress(long Folders, long Files, long Bytes, string CurrentFolder);

/// <summary>Resultado da varredura de uma unidade ou pasta.</summary>
public sealed record DiskUsageReport(
    FolderUsage Root,
    IReadOnlyList<LargeFile> LargestFiles,
    IReadOnlyList<KindUsage> Kinds,
    long FolderCount,
    long FileCount,
    TimeSpan Elapsed);
