using Clarion.Core.IO;
using Clarion.Core.Platform;

namespace Clarion.Core.Cleaning;

/// <summary>
/// Apaga o que está num <see cref="CleanupPlan"/> confirmado. Cada arquivo é conferido
/// de novo antes de ser apagado: precisa estar dentro da pasta que o autorizou, não pode
/// ter sido modificado desde a análise e nenhuma pasta do caminho pode ter virado um atalho
/// para outro lugar.
/// </summary>
public sealed class CleanupExecutor(
    IFileSystem fileSystem,
    IRecycleBin recycleBin,
    IProcessInspector processes,
    TimeProvider timeProvider)
{
    public Task<CleanupReport> ExecuteAsync(
        CleanupPlan plan,
        IProgress<CleanupProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return Task.Run(() => Execute(plan, progress, cancellationToken), cancellationToken);
    }

    private CleanupReport Execute(CleanupPlan plan, IProgress<CleanupProgress>? progress, CancellationToken cancellationToken)
    {
        var started = timeProvider.GetTimestamp();
        var total = plan.Categories.Sum(c => (long)c.Files.Count + (c.RecycleBin is null ? 0 : 1));
        long processed = 0;
        var results = new List<CategoryCleanupResult>(plan.Categories.Count);

        foreach (var scan in plan.Categories)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            var blocker = scan.Category.BlockingProcesses.FirstOrDefault(processes.IsRunning);
            if (blocker is not null)
            {
                results.Add(new CategoryCleanupResult(scan.Category, 0, 0, [], $"Feche o programa \"{blocker}\" para limpar esta categoria."));
                processed += scan.Files.Count + (scan.RecycleBin is null ? 0 : 1);
                progress?.Report(new CleanupProgress(processed, total, scan.Category.Name));
                continue;
            }

            long freed = 0;
            long deleted = 0;
            var skipped = new List<SkippedFile>();

            // Pastas já conferidas, para não perguntar de novo a cada arquivo.
            var folders = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            foreach (var scanned in scan.Files)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                var outcome = DeleteChecked(scanned, folders);
                switch (outcome)
                {
                    case DeleteOutcome.Deleted:
                        freed += scanned.File.Length;
                        deleted++;
                        break;
                    case DeleteOutcome.NotFound:
                        // Já sumiu sozinho: não conta como liberado nem como falha.
                        break;
                    default:
                        skipped.Add(new SkippedFile(scanned.File.FullPath, outcome));
                        break;
                }

                processed++;
                if (processed % 50 == 0)
                {
                    progress?.Report(new CleanupProgress(processed, total, scan.Category.Name));
                }
            }

            if (scan.RecycleBin is { } bin && !cancellationToken.IsCancellationRequested)
            {
                if (recycleBin.Empty())
                {
                    freed += bin.SizeBytes;
                    deleted += bin.ItemCount;
                }
                else
                {
                    skipped.Add(new SkippedFile("Lixeira", DeleteOutcome.Failed));
                }

                processed++;
            }

            foreach (var root in scan.DirectoryRoots)
            {
                RemoveEmptySubdirectories(root);
            }

            results.Add(new CategoryCleanupResult(scan.Category, freed, deleted, skipped));
            progress?.Report(new CleanupProgress(processed, total, scan.Category.Name));
        }

        return new CleanupReport(results, timeProvider.GetElapsedTime(started)) { Interrupted = processed < total };
    }

    private DeleteOutcome DeleteChecked(ScannedFile scanned, Dictionary<string, bool> folders)
    {
        if (!PathGuard.IsWithin(scanned.AuthorizedRoot, scanned.File.FullPath))
        {
            return DeleteOutcome.AccessDenied;
        }

        // O Clarion roda como administrador: seguir uma junção criada depois da análise apagaria
        // arquivos que a pessoa não viu na lista.
        if (PathGuard.ParentOf(scanned.File.FullPath) is { } folder && LeadsElsewhere(scanned.AuthorizedRoot, folder, folders))
        {
            return DeleteOutcome.AccessDenied;
        }

        var current = fileSystem.GetFile(scanned.File.FullPath);
        if (current is null)
        {
            return DeleteOutcome.NotFound;
        }

        if (current.LastWriteTimeUtc != scanned.File.LastWriteTimeUtc)
        {
            // Foi modificado depois da análise: algum programa está usando.
            return DeleteOutcome.InUse;
        }

        return fileSystem.DeleteFile(scanned.File.FullPath);
    }

    /// <summary>Alguma pasta entre a autorizada e esta é um link. A autorizada pode ser: a pessoa pode ter movido a Temp de disco.</summary>
    private bool LeadsElsewhere(string root, string folder, Dictionary<string, bool> known)
    {
        if (!PathGuard.IsWithin(root, folder))
        {
            return false;
        }

        if (!known.TryGetValue(folder, out var elsewhere))
        {
            elsewhere = fileSystem.IsLink(folder) || (PathGuard.ParentOf(folder) is { } parent && LeadsElsewhere(root, parent, known));
            known[folder] = elsewhere;
        }

        return elsewhere;
    }

    private void RemoveEmptySubdirectories(string root)
    {
        foreach (var child in fileSystem.EnumerateDirectories(root))
        {
            if (!PathGuard.IsWithin(root, child))
            {
                continue;
            }

            RemoveEmptySubdirectories(child);
            fileSystem.DeleteDirectoryIfEmpty(child);
        }
    }
}
