using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Clarion.Core.Platform;
using Clarion.Core.Security;
using Clarion.Core.Startup;

namespace Clarion.App.Services;

/// <summary>Um item para revisar junto com a chave que o libera.</summary>
public sealed record ReviewEntry(ReviewItem Item, string TrustKey);

/// <summary>O resultado de uma olhada. <paramref name="StartupCount"/> e <paramref name="NewDownloads"/> são o total olhado.</summary>
public sealed record ReviewResult(IReadOnlyList<ReviewEntry> Items, int StartupCount, int NewDownloads);

public interface IRiskScanner
{
    ReviewResult Scan(IReadOnlyList<string> trusted);
}

/// <summary>
/// Olha o que abre com o Windows e os programas novos em Downloads e na Área de Trabalho. Só lê: não
/// executa, não muda e não envia nada.
/// </summary>
public sealed class RiskScanner(IStartupPrograms startup, IKnownFolders folders, TimeProvider time) : IRiskScanner
{
    private const int MaxFiles = 400;

    private static readonly EnumerationOptions s_options = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = true,
        MaxRecursionDepth = 2,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Offline,
    };

    public ReviewResult Scan(IReadOnlyList<string> trusted)
    {
        ArgumentNullException.ThrowIfNull(trusted);
        var now = time.GetLocalNow();
        var known = new HashSet<string>(trusted, StringComparer.Ordinal);
        var found = new List<ReviewEntry>();

        var entries = startup.List().Where(e => e.IsEnabled).ToList();
        foreach (var entry in entries)
        {
            if (ResolveExecutable(entry) is { } path && !IsSelf(path))
            {
                Add(new FileFacts(path, ReadSignature(path), Startup: entry));
            }
        }

        var downloads = NewPrograms(now).ToList();
        foreach (var file in downloads.Where(f => !IsSelf(f.FullName)))
        {
            Add(new FileFacts(file.FullName, SignatureReader.Read(file.FullName),
                FileActions.ReadDownloadOrigin(file.FullName) is not null, AddedAt(file)));
        }

        return new ReviewResult(
            [.. found.DistinctBy(e => e.TrustKey).OrderByDescending(e => e.Item.Level).ThenBy(e => e.Item.FileName, StringComparer.CurrentCultureIgnoreCase)],
            entries.Count,
            downloads.Count);

        void Add(FileFacts facts)
        {
            if (RiskReview.Evaluate(facts, now) is { } item)
            {
                var key = RiskReview.TrustKey(item, Hash(item.Path));
                if (!known.Contains(key))
                {
                    found.Add(new ReviewEntry(item, key));
                }
            }
        }
    }

    // O que está na pasta do Windows só um administrador muda, e a assinatura fica num catálogo à parte.
    private SignatureState ReadSignature(string path) =>
        path.StartsWith(folders.WindowsDirectory.TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase)
            ? SignatureState.Unknown
            : SignatureReader.Read(path);

    private static IEnumerable<FileInfo> NewPrograms(DateTimeOffset now)
    {
        string[] places =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        ];
        return places
            .Where(Directory.Exists)
            .SelectMany(folder => new DirectoryInfo(folder).EnumerateFiles("*", s_options))
            .Where(file => RiskReview.IsRunnable(file.Name) && now - AddedAt(file) <= RiskReview.NewFile)
            .Take(MaxFiles);
    }

    private static DateTimeOffset AddedAt(FileInfo file) => new(file.CreationTimeUtc, TimeSpan.Zero);

    /// <summary>O programa por trás da entrada; o atalho da pasta Inicializar é seguido até o destino.</summary>
    private static string? ResolveExecutable(StartupEntry entry)
    {
        var path = entry.ExecutablePath;
        if (path is not null && path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            path = ReadShortcut(path);
        }

        if (path is null)
        {
            return null;
        }

        if (Path.IsPathFullyQualified(path))
        {
            return File.Exists(path) ? path : null;
        }

        // Só o nome (ex.: "powershell.exe ..."): o Windows procura nas pastas dele.
        string[] places = [Environment.SystemDirectory, Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0"), Environment.GetFolderPath(Environment.SpecialFolder.Windows)];
        return places.Select(folder => Path.Combine(folder, Path.HasExtension(path) ? path : path + ".exe")).FirstOrDefault(File.Exists);
    }

    private static string? ReadShortcut(string link)
    {
        try
        {
            if (Type.GetTypeFromProgID("WScript.Shell") is not { } type || Activator.CreateInstance(type) is not { } shell)
            {
                return null;
            }

            var shortcut = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [link], CultureInfo.InvariantCulture);
            return shortcut?.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null, CultureInfo.InvariantCulture) as string is { Length: > 0 } target ? target : null;
        }
        catch (Exception ex) when (ex is COMException or TargetInvocationException or MissingMethodException or FileNotFoundException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsSelf(string path) => string.Equals(path, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);

    private static string Hash(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }
}
