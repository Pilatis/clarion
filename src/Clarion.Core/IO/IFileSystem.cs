namespace Clarion.Core.IO;

/// <summary>
/// Acesso ao sistema de arquivos. Existe para que o motor de limpeza possa ser
/// testado sem tocar no disco real.
/// </summary>
public interface IFileSystem
{
    bool DirectoryExists(string path);

    bool FileExists(string path);

    /// <summary>A pasta é um link simbólico ou uma junção, que leva para outro lugar do disco.</summary>
    bool IsLink(string path);

    FileEntry? GetFile(string path);

    /// <summary>
    /// Lista arquivos sem seguir links simbólicos ou junções e ignorando pastas sem permissão.
    /// </summary>
    IEnumerable<FileEntry> EnumerateFiles(string directory, string searchPattern, bool recursive);

    /// <summary>Lista subpastas diretas, sem seguir links simbólicos ou junções.</summary>
    IEnumerable<string> EnumerateDirectories(string directory);

    DeleteOutcome DeleteFile(string path);

    /// <summary>Apaga a pasta somente se estiver vazia. Retorna true se apagou.</summary>
    bool DeleteDirectoryIfEmpty(string path);
}
