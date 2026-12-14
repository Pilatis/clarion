using System.Diagnostics;
using Clarion.Core.IO;

namespace Clarion.Core.DiskUsage;

/// <summary>
/// Percorre uma unidade ou pasta somando o tamanho de cada pasta e guardando os maiores
/// arquivos. Só lê: nada é alterado. Pastas sem permissão e links são ignorados.
/// </summary>
public sealed class DiskUsageScanner(IFileSystem fileSystem)
{
    /// <summary>Pastas menores que isso não entram na árvore (o tamanho delas continua somado na pasta de cima).</summary>
    public const long MinimumFolderSize = 1024 * 1024;

    public DiskUsageReport Scan(
        string rootPath,
        int maxFiles = 500,
        IProgress<DiskScanProgress>? progress = null,
        int maxPerKind = 150,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFiles);
        ArgumentOutOfRangeException.ThrowIfNegative(maxPerKind);

        var stopwatch = Stopwatch.StartNew();
        var state = new ScanState(maxFiles, maxPerKind, progress, cancellationToken);
        var normalized = PathGuard.Normalize(rootPath);
        var root = new FolderUsage(normalized, DisplayName(normalized), parent: null);

        Visit(root, state);
        root.SortAndTrim(MinimumFolderSize);
        progress?.Report(new DiskScanProgress(state.Folders, state.Files, root.Size, normalized));

        // Os maiores no geral mais os maiores de cada tipo: assim um tipo com muitos arquivos
        // pequenos (fotos, documentos) ainda tem o que mostrar quando é filtrado.
        var largest = state.Largest.UnorderedItems
            .Concat(state.LargestByKind.Values.SelectMany(q => q.UnorderedItems))
            .Select(i => i.Element)
            .DistinctBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(f => f.Size)
            .ToList();
        var kinds = state.Kinds
            .Where(k => k.Value.Size > 0)
            .Select(k => new KindUsage(k.Key, k.Value.Size, k.Value.Count))
            .OrderByDescending(k => k.Size)
            .ToList();

        return new DiskUsageReport(root, largest, kinds, state.Folders, state.Files, stopwatch.Elapsed);
    }

    private void Visit(FolderUsage folder, ScanState state)
    {
        state.CancellationToken.ThrowIfCancellationRequested();
        state.Folders++;

        foreach (var file in fileSystem.EnumerateFiles(folder.Path, "*", recursive: false))
        {
            state.Files++;
            folder.OwnFilesSize += file.Length;
            folder.FileCount++;

            var kind = FileKinds.Classify(file.FullPath);
            state.AddKind(kind, file.Length);
            state.OfferLargest(new LargeFile(file.FullPath, file.Length, file.LastWriteTimeUtc, kind));
        }

        folder.Size = folder.OwnFilesSize;
        state.Bytes += folder.OwnFilesSize;
        state.MaybeReport(folder.Path);

        foreach (var directory in fileSystem.EnumerateDirectories(folder.Path))
        {
            var child = new FolderUsage(directory, DisplayName(directory), folder);
            Visit(child, state);
            folder.Size += child.Size;
            folder.FileCount += child.FileCount;
            folder.AddChild(child);
        }
    }

    private static string DisplayName(string path)
    {
        var name = PathGuard.IsRoot(path) ? string.Empty : PathGuard.FileName(path);
        return string.IsNullOrEmpty(name) ? path : name;
    }

    private sealed class ScanState(int maxFiles, int maxPerKind, IProgress<DiskScanProgress>? progress, CancellationToken cancellationToken)
    {
        private long _lastReport = Environment.TickCount64;

        public CancellationToken CancellationToken { get; } = cancellationToken;

        public long Folders { get; set; }

        public long Files { get; set; }

        public long Bytes { get; set; }

        // Fila de prioridade pelo tamanho: o menor sai primeiro, então sobram os maiores.
        public PriorityQueue<LargeFile, long> Largest { get; } = new();

        public Dictionary<FileKind, PriorityQueue<LargeFile, long>> LargestByKind { get; } = [];

        public Dictionary<FileKind, (long Size, long Count)> Kinds { get; } = [];

        public void AddKind(FileKind kind, long size)
        {
            var current = Kinds.GetValueOrDefault(kind);
            Kinds[kind] = (current.Size + size, current.Count + 1);
        }

        public void OfferLargest(LargeFile file)
        {
            Offer(Largest, file, maxFiles);
            if (maxPerKind > 0)
            {
                if (!LargestByKind.TryGetValue(file.Kind, out var queue))
                {
                    queue = new PriorityQueue<LargeFile, long>();
                    LargestByKind[file.Kind] = queue;
                }

                Offer(queue, file, maxPerKind);
            }
        }

        private static void Offer(PriorityQueue<LargeFile, long> queue, LargeFile file, int limit)
        {
            if (queue.Count < limit)
            {
                queue.Enqueue(file, file.Size);
            }
            else if (queue.TryPeek(out _, out var smallest) && file.Size > smallest)
            {
                queue.EnqueueDequeue(file, file.Size);
            }
        }

        public void MaybeReport(string folder)
        {
            if (progress is null)
            {
                return;
            }

            var now = Environment.TickCount64;
            if (now - _lastReport >= 150)
            {
                _lastReport = now;
                progress.Report(new DiskScanProgress(Folders, Files, Bytes, folder));
            }
        }
    }
}
