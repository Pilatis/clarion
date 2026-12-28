namespace Clarion.Core.Hardware;

/// <summary>Uma pasta para copiar e onde ela vai ficar.</summary>
public sealed record RescueFolder(string From, string To);

/// <summary>Como a cópia está indo. Antes de copiar, conta quanto há para copiar.</summary>
public sealed record RescueProgress(bool Counting, int Files, int TotalFiles, long Bytes, long TotalBytes)
{
    public double Percent => TotalBytes > 0 ? Math.Min(100, 100.0 * Bytes / TotalBytes) : 0;
}

/// <summary>Como a cópia terminou.</summary>
/// <remarks><see cref="Failed"/>: o que o disco não conseguiu ler, com o caminho completo.</remarks>
public sealed record RescueResult(int Copied, int AlreadyThere, IReadOnlyList<string> Failed, bool Stopped, bool OutOfSpace);

/// <summary>
/// Copia os arquivos de um disco que está falhando. Um arquivo que não abre não para os outros, nada é
/// apagado da origem, e rodar de novo para o mesmo lugar continua de onde parou.
/// </summary>
public static class RescueCopy
{
    private const int DiskFull = unchecked((int)0x80070070);
    private const int BufferLength = 1 << 20;
    private const string Partial = ".parcial";

    /// <summary>Arquivos que estão só na nuvem: copiar baixaria tudo, e eles não correm risco.</summary>
    private const FileAttributes OnlyInCloud = FileAttributes.Offline | (FileAttributes)0x0040_0000;

    private static readonly HashSet<string> s_systemNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "$RECYCLE.BIN", "System Volume Information", "$WinREAgent", "Config.Msi", "Recovery", "pagefile.sys", "hiberfil.sys", "swapfile.sys", "DumpStack.log.tmp",
    };

    public static async Task<RescueResult> RunAsync(IReadOnlyList<RescueFolder> folders, IProgress<RescueProgress>? progress, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(folders);
        var failed = new List<string>();
        var files = new List<(string From, string To, long Bytes)>();
        var total = 0L;
        try
        {
            foreach (var folder in folders)
            {
                foreach (var file in Find(folder, failed, cancellation))
                {
                    files.Add(file);
                    total += file.Bytes;
                    if (files.Count % 500 == 0)
                    {
                        progress?.Report(new RescueProgress(true, 0, files.Count, 0, total));
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            return new RescueResult(0, 0, failed, Stopped: true, OutOfSpace: false);
        }

        var (copied, there, done) = (0, 0, 0L);
        var buffer = new byte[BufferLength];
        for (var i = 0; i < files.Count; i++)
        {
            var (from, to, bytes) = files[i];
            progress?.Report(new RescueProgress(false, i, files.Count, done, total));
            try
            {
                if (IsAlreadyThere(from, to))
                {
                    there++;
                }
                else
                {
                    var (index, before) = (i, done);
                    await CopyAsync(from, to, buffer, sent => progress?.Report(new RescueProgress(false, index, files.Count, before + sent, total)), cancellation).ConfigureAwait(false);
                    copied++;
                }
            }
            catch (OperationCanceledException)
            {
                return new RescueResult(copied, there, failed, Stopped: true, OutOfSpace: false);
            }
            catch (IOException error) when (error.HResult == DiskFull)
            {
                return new RescueResult(copied, there, failed, Stopped: true, OutOfSpace: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                failed.Add(from);
            }

            done += bytes;
        }

        progress?.Report(new RescueProgress(false, files.Count, files.Count, total, total));
        return new RescueResult(copied, there, failed, Stopped: false, OutOfSpace: false);
    }

    private static IEnumerable<(string From, string To, long Bytes)> Find(RescueFolder root, List<string> failed, CancellationToken cancellation)
    {
        var pending = new Stack<string>([root.From]);
        while (pending.TryPop(out var folder))
        {
            cancellation.ThrowIfCancellationRequested();
            FileSystemInfo[] items;
            try
            {
                items = new DirectoryInfo(folder).GetFileSystemInfos();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                failed.Add(folder);
                continue;
            }

            foreach (var item in items)
            {
                if (s_systemNames.Contains(item.Name))
                {
                    continue;
                }

                if (item is FileInfo file)
                {
                    if ((file.Attributes & OnlyInCloud) == 0)
                    {
                        yield return (file.FullName, Path.Combine(root.To, Path.GetRelativePath(root.From, file.FullName)), file.Length);
                    }
                }
                else if (item.LinkTarget is null)
                {
                    // Atalhos de pasta (junções) levam a outro lugar, às vezes a ela mesma.
                    pending.Push(item.FullName);
                }
            }
        }
    }

    private static bool IsAlreadyThere(string from, string to)
    {
        var (source, copy) = (new FileInfo(from), new FileInfo(to));

        // Dois segundos de folga: pendrives em FAT arredondam a data.
        return copy.Exists && copy.Length == source.Length && (copy.LastWriteTimeUtc - source.LastWriteTimeUtc).Duration() <= TimeSpan.FromSeconds(2);
    }

    /// <summary>Copia para um nome provisório e só então troca: parar no meio nunca deixa um arquivo pela metade com cara de inteiro.</summary>
    private static async Task CopyAsync(string from, string to, byte[] buffer, Action<long> sent, CancellationToken cancellation)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        var partial = to + Partial;
        try
        {
            var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan | FileOptions.Asynchronous);
            await using (source.ConfigureAwait(false))
            {
                var target = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.Asynchronous);
                await using (target.ConfigureAwait(false))
                {
                    var written = 0L;
                    int read;
                    while ((read = await source.ReadAsync(buffer, cancellation).ConfigureAwait(false)) > 0)
                    {
                        await target.WriteAsync(buffer.AsMemory(0, read), cancellation).ConfigureAwait(false);
                        written += read;
                        sent(written);
                    }
                }
            }

            File.SetLastWriteTimeUtc(partial, File.GetLastWriteTimeUtc(from));
            File.Move(partial, to, overwrite: true);
        }
        catch
        {
            TryDelete(partial);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Fica o provisório: a próxima cópia escreve por cima.
        }
    }
}
