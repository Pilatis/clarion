using System.Diagnostics;
using System.Security.Cryptography;
using Clarion.Core.IO;

namespace Clarion.Core.Duplicates;

/// <summary>
/// Acha arquivos repetidos sem ler o disco inteiro à toa, em três etapas:
/// 1. agrupa por tamanho (arquivos de tamanhos diferentes nunca são iguais);
/// 2. dos que empatam, lê só o começo, o meio e o fim e compara essa amostra;
/// 3. só quem continua empatado é lido por inteiro e comparado pelo SHA-256.
/// Assim, um grupo só é mostrado quando o conteúdo é idêntico byte a byte (na prática).
/// Antes de tudo, <see cref="DuplicateSafety"/> tira da lista o que é do Windows, de programas,
/// de jogos e de ferramentas de programação.
/// </summary>
public sealed class DuplicateFinder(IFileSystem fileSystem, IFileReader reader, string? windowsFolder = null)
{
    private const int SampleBlock = 16 * 1024;

    /// <param name="roots">Pastas onde procurar (uma pasta dentro de outra é lida só uma vez).</param>
    /// <param name="minSize">Arquivos menores que isso ficam de fora (ícones, configurações...).</param>
    /// <param name="progress">Andamento.</param>
    /// <param name="cancellationToken">Para cancelar.</param>
    public DuplicateReport Find(
        IEnumerable<string> roots,
        long minSize = 100 * 1024,
        IProgress<DuplicateScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var clock = Stopwatch.StartNew();
        var folders = DistinctRoots(roots);

        // 1. Listar e agrupar por tamanho
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bySize = new Dictionary<long, List<DuplicateFile>>();
        var count = 0;
        var skipped = 0;
        foreach (var folder in folders)
        {
            foreach (var entry in fileSystem.EnumerateFiles(folder, "*", recursive: true))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.Length < Math.Max(1, minSize) || !seen.Add(entry.FullPath))
                {
                    continue;
                }

                if (!DuplicateSafety.CanCompare(entry, windowsFolder))
                {
                    skipped++;
                    continue;
                }

                count++;
                if (!bySize.TryGetValue(entry.Length, out var list))
                {
                    bySize[entry.Length] = list = [];
                }

                list.Add(new DuplicateFile(entry.FullPath, entry.Length, entry.LastWriteTimeUtc));
                if (count % 500 == 0)
                {
                    progress?.Report(new DuplicateScanProgress(DuplicatePhase.Listing, count, 0, 0, entry.FullPath));
                }
            }
        }

        var sameSize = bySize.Values.Where(l => l.Count > 1).ToList();

        // 2. Amostra
        var candidates = new List<List<DuplicateFile>>();
        var sampleTotal = sameSize.Sum(l => l.Count);
        var sampled = 0;
        foreach (var group in sameSize)
        {
            foreach (var (_, bucket) in Split(group, Sample, ref sampled, sampleTotal, DuplicatePhase.Sampling, count, progress, cancellationToken))
            {
                candidates.Add(bucket);
            }
        }

        // 3. Conteúdo inteiro (arquivos pequenos já foram lidos inteiros na amostra)
        var groups = new List<DuplicateGroup>();
        var fullTotal = candidates.Sum(l => l.Count);
        var compared = 0;
        foreach (var candidate in candidates)
        {
            var size = candidate[0].Size;
            if (size <= SampleBlock * 3)
            {
                compared += candidate.Count;
                groups.Add(new DuplicateGroup(size, Sample(candidate[0]) ?? string.Empty, Order(candidate)));
                continue;
            }

            foreach (var (hash, bucket) in Split(candidate, f => FullHash(f, cancellationToken), ref compared, fullTotal, DuplicatePhase.Comparing, count, progress, cancellationToken))
            {
                groups.Add(new DuplicateGroup(size, hash, Order(bucket)));
            }
        }

        progress?.Report(new DuplicateScanProgress(DuplicatePhase.Comparing, count, fullTotal, fullTotal, null));
        return new DuplicateReport(
            [.. groups.OrderByDescending(g => g.WastedBytes).ThenBy(g => g.Files[0].Path, StringComparer.OrdinalIgnoreCase)],
            count,
            clock.Elapsed,
            skipped);
    }

    /// <summary>Separa um grupo pela chave; devolve só os pedaços com mais de um arquivo.</summary>
    private static List<(string Key, List<DuplicateFile> Files)> Split(
        List<DuplicateFile> files,
        Func<DuplicateFile, string?> key,
        ref int done,
        int total,
        DuplicatePhase phase,
        int seen,
        IProgress<DuplicateScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var buckets = new Dictionary<string, List<DuplicateFile>>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var k = key(file);
            done++;
            progress?.Report(new DuplicateScanProgress(phase, seen, done, total, file.Path));
            if (k is null)
            {
                continue; // não deu para ler: fica de fora, por segurança
            }

            if (!buckets.TryGetValue(k, out var list))
            {
                buckets[k] = list = [];
            }

            list.Add(file);
        }

        return [.. buckets.Where(b => b.Value.Count > 1).Select(b => (b.Key, b.Value))];
    }

    /// <summary>Começo, meio e fim (ou o arquivo inteiro, se for pequeno).</summary>
    private string? Sample(DuplicateFile file)
    {
        try
        {
            using var stream = reader.OpenRead(file.Path);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[SampleBlock];
            var length = stream.Length;
            if (length <= SampleBlock * 3)
            {
                Feed(stream, sha, buffer, length);
            }
            else
            {
                foreach (var offset in new[] { 0, (length / 2) - (SampleBlock / 2), length - SampleBlock })
                {
                    stream.Position = offset;
                    Feed(stream, sha, buffer, SampleBlock);
                }
            }

            return Convert.ToHexString(sha.GetHashAndReset());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private string? FullHash(DuplicateFile file, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = reader.OpenRead(file.Path);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[1 << 20];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                sha.AppendData(buffer, 0, read);
            }

            return Convert.ToHexString(sha.GetHashAndReset());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void Feed(Stream stream, IncrementalHash sha, byte[] buffer, long count)
    {
        while (count > 0)
        {
            var read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
            if (read <= 0)
            {
                break;
            }

            sha.AppendData(buffer, 0, read);
            count -= read;
        }
    }

    private static List<DuplicateFile> Order(List<DuplicateFile> files) =>
        [.. files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)];

    /// <summary>Tira pastas repetidas ou que estão dentro de outra da lista.</summary>
    private static List<string> DistinctRoots(IEnumerable<string> roots)
    {
        var normalized = roots.Where(r => !string.IsNullOrWhiteSpace(r)).Select(PathGuard.Normalize)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(r => r.Length).ToList();
        var result = new List<string>();
        foreach (var root in normalized)
        {
            if (!result.Any(r => PathGuard.IsWithin(r, root)))
            {
                result.Add(root);
            }
        }

        return result;
    }
}
