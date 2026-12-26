using Clarion.Core.DiskUsage;

namespace Clarion.Core.Duplicates;

/// <summary>Abre arquivos para leitura. Existe para testar a busca de duplicados sem disco.</summary>
public interface IFileReader
{
    Stream OpenRead(string path);
}

/// <summary>Leitura do disco real, compartilhando o arquivo com quem já estiver usando.</summary>
public sealed class PhysicalFileReader : IFileReader
{
    public Stream OpenRead(string path) =>
        new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
}

/// <summary>Em que parte da busca está.</summary>
public enum DuplicatePhase
{
    Listing,
    Sampling,
    Comparing,
}

/// <param name="Phase">Etapa atual.</param>
/// <param name="FilesSeen">Arquivos encontrados até agora.</param>
/// <param name="Done">Itens já conferidos nesta etapa.</param>
/// <param name="Total">Itens da etapa (0 quando ainda não se sabe).</param>
/// <param name="Current">Arquivo sendo lido.</param>
public sealed record DuplicateScanProgress(DuplicatePhase Phase, int FilesSeen, int Done, int Total, string? Current);

/// <summary>Uma das cópias.</summary>
public sealed record DuplicateFile(string Path, long Size, DateTime LastWriteTimeUtc);

/// <summary>Arquivos com exatamente o mesmo conteúdo.</summary>
public sealed record DuplicateGroup(long Size, string Hash, IReadOnlyList<DuplicateFile> Files)
{
    /// <summary>Espaço que volta se ficar só uma cópia.</summary>
    public long WastedBytes => Size * (Files.Count - 1);

    public FileKind Kind => FileKinds.Classify(Files[0].Path);
}

/// <param name="Groups">Grupos de arquivos iguais.</param>
/// <param name="FilesScanned">Arquivos que entraram na comparação.</param>
/// <param name="Elapsed">Tempo da busca.</param>
/// <param name="FilesProtected">Arquivos deixados de fora por serem do sistema, de programas, de jogos ou de projetos.</param>
public sealed record DuplicateReport(IReadOnlyList<DuplicateGroup> Groups, int FilesScanned, TimeSpan Elapsed, int FilesProtected = 0)
{
    public long WastedBytes => Groups.Sum(g => g.WastedBytes);

    public int ExtraCopies => Groups.Sum(g => g.Files.Count - 1);
}
