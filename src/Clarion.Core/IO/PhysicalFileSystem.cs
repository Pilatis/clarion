namespace Clarion.Core.IO;

/// <summary>Implementação de <see cref="IFileSystem"/> sobre o disco real.</summary>
public sealed class PhysicalFileSystem : IFileSystem
{
    private const int SharingViolation = unchecked((int)0x80070020);
    private const int LockViolation = unchecked((int)0x80070021);

    private static readonly EnumerationOptions s_recursive = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Device,
        ReturnSpecialDirectories = false,
    };

    private static readonly EnumerationOptions s_topLevel = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Device,
        ReturnSpecialDirectories = false,
    };

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public bool FileExists(string path) => File.Exists(path);

    public bool IsLink(string path)
    {
        var info = new DirectoryInfo(path);
        return info.Exists && (info.Attributes & FileAttributes.ReparsePoint) != 0 && info.LinkTarget is not null;
    }

    public FileEntry? GetFile(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? new FileEntry(info.FullName, info.Length, info.LastWriteTimeUtc) : null;
    }

    public IEnumerable<FileEntry> EnumerateFiles(string directory, string searchPattern, bool recursive)
    {
        if (!Directory.Exists(directory))
        {
            yield break;
        }

        var root = new DirectoryInfo(directory);
        IEnumerable<FileInfo> files;
        try
        {
            files = root.EnumerateFiles(searchPattern, recursive ? s_recursive : s_topLevel);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            yield break;
        }

        using var enumerator = files.GetEnumerator();
        while (true)
        {
            FileEntry entry;
            try
            {
                if (!enumerator.MoveNext())
                {
                    yield break;
                }

                var file = enumerator.Current;
                entry = new FileEntry(file.FullName, file.Length, file.LastWriteTimeUtc, file.Attributes);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Pasta removida ou bloqueada durante a varredura: segue com o que já foi lido.
                yield break;
            }

            yield return entry;
        }
    }

    public IEnumerable<string> EnumerateDirectories(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        try
        {
            return Directory.EnumerateDirectories(directory, "*", s_topLevel).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public DeleteOutcome DeleteFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return DeleteOutcome.NotFound;
            }

            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return DeleteOutcome.AccessDenied;
            }

            info.Delete();
            return DeleteOutcome.Deleted;
        }
        catch (IOException ex) when (ex.HResult is SharingViolation or LockViolation)
        {
            return DeleteOutcome.InUse;
        }
        catch (UnauthorizedAccessException)
        {
            return DeleteOutcome.AccessDenied;
        }
        catch (IOException)
        {
            return DeleteOutcome.Failed;
        }
    }

    public bool DeleteDirectoryIfEmpty(string path)
    {
        try
        {
            var info = new DirectoryInfo(path);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return false;
            }

            if (info.EnumerateFileSystemInfos().Any())
            {
                return false;
            }

            info.Delete(recursive: false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
