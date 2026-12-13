using Limpador.Core.IO;
using Limpador.Core.Platform;

namespace Limpador.Core.Cleaning;

/// <summary>
/// Analisa categorias e calcula o que pode ser liberado. Nunca apaga nada.
/// </summary>
public sealed class CleanupScanner(
    IFileSystem fileSystem,
    IRecycleBin recycleBin,
    IProcessInspector processes,
    IElevation elevation,
    IKnownFolders folders,
    TimeProvider timeProvider)
{
    public Task<IReadOnlyList<CategoryScanResult>> ScanAsync(
        IEnumerable<CleanupCategory> categories,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(categories);
        var list = categories.ToList();

        return Task.Run<IReadOnlyList<CategoryScanResult>>(
            () =>
            {
                var results = new List<CategoryScanResult>(list.Count);
                for (var i = 0; i < list.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    progress?.Report(new ScanProgress(i, list.Count, list[i].Name));
                    results.Add(ScanCategory(list[i], cancellationToken));
                }

                progress?.Report(new ScanProgress(list.Count, list.Count, string.Empty));
                return results;
            },
            cancellationToken);
    }

    internal CategoryScanResult ScanCategory(CleanupCategory category, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var files = new List<ScannedFile>();
        var directoryRoots = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        RecycleBinInfo? recycleInfo = null;

        foreach (var target in category.Targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (target)
            {
                case DirectoryTarget directory:
                    if (!PathGuard.IsSafeRoot(directory.Path, folders.ProtectedFolders)
                        || !fileSystem.DirectoryExists(directory.Path))
                    {
                        continue;
                    }

                    if (directory.RemoveEmptySubdirectories && directory.Recursive)
                    {
                        directoryRoots.Add(directory.Path);
                    }

                    foreach (var file in fileSystem.EnumerateFiles(directory.Path, directory.SearchPattern, directory.Recursive))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (now - file.LastWriteTimeUtc < directory.MinimumAge)
                        {
                            continue;
                        }

                        if (PathGuard.IsWithin(directory.Path, file.FullPath) && seen.Add(file.FullPath))
                        {
                            files.Add(new ScannedFile(file, directory.Path));
                        }
                    }

                    break;

                case FileTarget single:
                    var parent = Path.GetDirectoryName(single.Path.Replace('\\', Path.DirectorySeparatorChar));
                    if (parent is null || !PathGuard.IsSafeRoot(parent, folders.ProtectedFolders))
                    {
                        continue;
                    }

                    var entry = fileSystem.GetFile(single.Path);
                    if (entry is not null && seen.Add(entry.FullPath))
                    {
                        files.Add(new ScannedFile(entry, parent));
                    }

                    break;

                case RecycleBinTarget:
                    recycleInfo = recycleBin.Query();
                    break;
            }
        }

        return new CategoryScanResult
        {
            Category = category,
            Files = files,
            DirectoryRoots = directoryRoots,
            RecycleBin = recycleInfo,
            RunningBlockers = [.. category.BlockingProcesses.Where(processes.IsRunning)],
            NeedsElevation = category.RequiresAdministrator && !elevation.IsAdministrator,
        };
    }
}
