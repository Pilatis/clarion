using System.IO.Enumeration;
using Clarion.Core.IO;

namespace Clarion.Core.Tests.Fakes;

/// <summary>Sistema de arquivos em memória com caminhos no formato do Windows.</summary>
internal sealed class FakeFileSystem : IFileSystem
{
    private readonly Dictionary<string, FileEntry> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _directories = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _locked = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _links = new(StringComparer.OrdinalIgnoreCase);

    public List<string> DeletedFiles { get; } = [];

    public List<string> DeletedDirectories { get; } = [];

    public FakeFileSystem AddFile(string path, long length, DateTime lastWriteUtc, FileAttributes attributes = FileAttributes.Normal)
    {
        var normalized = PathGuard.Normalize(path);
        _files[normalized] = new FileEntry(normalized, length, lastWriteUtc, attributes);
        AddDirectory(Parent(normalized)!);
        return this;
    }

    public FakeFileSystem AddDirectory(string path)
    {
        var current = PathGuard.Normalize(path);
        while (!string.IsNullOrEmpty(current))
        {
            _directories.Add(current);
            current = Parent(current);
        }

        return this;
    }

    public FakeFileSystem Lock(string path)
    {
        _locked.Add(PathGuard.Normalize(path));
        return this;
    }

    /// <summary>A pasta vira uma junção para outro lugar.</summary>
    public void ReplaceWithLink(string path) => _links.Add(PathGuard.Normalize(path));

    public bool IsLink(string path) => _links.Contains(PathGuard.Normalize(path));

    public void Touch(string path, DateTime lastWriteUtc)
    {
        var normalized = PathGuard.Normalize(path);
        _files[normalized] = _files[normalized] with { LastWriteTimeUtc = lastWriteUtc };
    }

    public bool Contains(string path) => _files.ContainsKey(PathGuard.Normalize(path));

    public bool DirectoryExists(string path) => _directories.Contains(PathGuard.Normalize(path));

    public bool FileExists(string path) => Contains(path);

    public FileEntry? GetFile(string path) => _files.GetValueOrDefault(PathGuard.Normalize(path));

    public IEnumerable<FileEntry> EnumerateFiles(string directory, string searchPattern, bool recursive)
    {
        var root = PathGuard.Normalize(directory);
        return _files.Values
            .Where(f => recursive ? PathGuard.IsWithin(root, f.FullPath) : string.Equals(Parent(f.FullPath), root, StringComparison.OrdinalIgnoreCase))
            .Where(f => FileSystemName.MatchesSimpleExpression(searchPattern, Name(f.FullPath)))
            .ToList();
    }

    public IEnumerable<string> EnumerateDirectories(string directory)
    {
        var root = PathGuard.Normalize(directory);
        return _directories.Where(d => string.Equals(Parent(d), root, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public DeleteOutcome DeleteFile(string path)
    {
        var normalized = PathGuard.Normalize(path);
        if (_locked.Contains(normalized))
        {
            return DeleteOutcome.InUse;
        }

        if (!_files.Remove(normalized))
        {
            return DeleteOutcome.NotFound;
        }

        DeletedFiles.Add(normalized);
        return DeleteOutcome.Deleted;
    }

    public bool DeleteDirectoryIfEmpty(string path)
    {
        var normalized = PathGuard.Normalize(path);
        var hasChildren = _files.Keys.Any(f => PathGuard.IsWithin(normalized, f))
            || _directories.Any(d => PathGuard.IsWithin(normalized, d));
        if (hasChildren || !_directories.Remove(normalized))
        {
            return false;
        }

        DeletedDirectories.Add(normalized);
        return true;
    }

    private static string? Parent(string path) => PathGuard.ParentOf(path);

    private static string Name(string path) => path[(path.LastIndexOf('\\') + 1)..];
}
