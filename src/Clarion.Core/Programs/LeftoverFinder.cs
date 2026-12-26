using System.Globalization;
using System.Text;
using Clarion.Core.IO;

namespace Clarion.Core.Programs;

/// <summary>
/// Procura pastas que um programa deixou depois de desinstalado. É conservador de propósito:
/// só aponta a pasta de instalação e pastas com o nome exato do programa (ou "Fabricante\Programa")
/// dentro de Arquivos de Programas, ProgramData e AppData. Nunca aponta pastas de fabricante,
/// pastas do Windows nem pastas que outro programa instalado ainda usa.
/// </summary>
public sealed class LeftoverFinder(IFileSystem fileSystem)
{
    private static readonly string[] s_neverTouch =
    [
        "microsoft", "windows", "commonfiles", "packages", "temp", "programs", "windowsapps",
        "microsoftnet", "windowsdefender", "windowspowershell", "internetexplorer", "clarion",
        "programfiles", "programfilesx86", "desktop", "documents", "downloads", "pictures", "videos", "music", "appdata", "programdata",
    ];

    /// <param name="program">O programa que acabou de sair.</param>
    /// <param name="roots">Arquivos de Programas (64 e 32), ProgramData, AppData\Roaming, AppData\Local, AppData\LocalLow.</param>
    /// <param name="stillInstalled">Os programas que continuam instalados, para não mexer nas pastas deles.</param>
    public IReadOnlyList<Leftover> Find(InstalledProgram program, IEnumerable<string> roots, IEnumerable<InstalledProgram> stillInstalled)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(stillInstalled);

        var rootList = roots.Where(r => !string.IsNullOrWhiteSpace(r)).Select(PathGuard.Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var others = stillInstalled
            .Where(p => p.Id != program.Id && p.InstallLocation is not null)
            .Select(p => PathGuard.Normalize(p.InstallLocation!))
            .ToList();

        var names = NameVariants(program);
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (program.InstallLocation is { } location)
        {
            var normalized = PathGuard.Normalize(location);
            if (rootList.Any(r => PathGuard.IsWithin(r, normalized)) && fileSystem.DirectoryExists(normalized))
            {
                found[normalized] = "pasta onde o programa estava instalado";
            }
        }

        var publisher = Key(program.Publisher);
        foreach (var root in rootList)
        {
            foreach (var folder in SafeDirectories(root))
            {
                var key = Key(PathGuard.FileName(folder));
                if (names.Contains(key))
                {
                    found.TryAdd(folder, "pasta com o nome do programa");
                }
                else if (publisher.Length > 2 && key == publisher)
                {
                    foreach (var inner in SafeDirectories(folder))
                    {
                        if (names.Contains(Key(PathGuard.FileName(inner))))
                        {
                            found.TryAdd(inner, "pasta do programa dentro da pasta do fabricante");
                        }
                    }
                }
            }
        }

        return [.. found
            .Where(f => IsAllowed(f.Key, rootList, others))
            .Select(f => new Leftover(f.Key, SizeOf(f.Key), f.Value))
            .OrderByDescending(l => l.SizeBytes)];
    }

    /// <summary>"Spotify", "Mozilla Firefox" e "Firefox" (sem o fabricante), sem versão nem "(x64)".</summary>
    public static HashSet<string> NameVariants(InstalledProgram program)
    {
        ArgumentNullException.ThrowIfNull(program);
        var variants = new HashSet<string>(StringComparer.Ordinal);
        var name = StripDecorations(program.Name);
        Add(variants, name);

        if (program.Publisher is { } publisher)
        {
            var first = publisher.Split([' ', ',', '.'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            foreach (var prefix in new[] { publisher, first })
            {
                if (prefix is { Length: > 2 } && name.StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase))
                {
                    Add(variants, name[(prefix.Length + 1)..]);
                }
            }
        }

        if (program.InstallLocation is { } location)
        {
            Add(variants, PathGuard.FileName(location));
        }

        return variants;
    }

    /// <summary>Compara nomes sem acento, espaço, pontuação nem maiúsculas.</summary>
    public static string Key(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        return builder.ToString();
    }

    private static void Add(HashSet<string> set, string? text)
    {
        var key = Key(text);
        if (key.Length >= 3 && !s_neverTouch.Contains(key))
        {
            set.Add(key);
        }
    }

    /// <summary>Tira versão e marcas de arquitetura: "7-Zip 24.08 (x64)" vira "7-Zip".</summary>
    private static string StripDecorations(string name)
    {
        var words = name
            .Replace("(x64)", " ", StringComparison.OrdinalIgnoreCase)
            .Replace("(x86)", " ", StringComparison.OrdinalIgnoreCase)
            .Replace("(64-bit)", " ", StringComparison.OrdinalIgnoreCase)
            .Replace("(32-bit)", " ", StringComparison.OrdinalIgnoreCase)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !(w.Length > 0 && (char.IsDigit(w[0]) || (w[0] is 'v' or 'V' && w.Length > 1 && char.IsDigit(w[1]))) && w.Contains('.', StringComparison.Ordinal)))
            .Where(w => w is not "-" and not "x64" and not "x86" and not "64-bit" and not "32-bit");
        return string.Join(' ', words).Trim();
    }

    private bool IsAllowed(string folder, List<string> roots, List<string> others)
    {
        if (roots.Any(r => string.Equals(r, folder, StringComparison.OrdinalIgnoreCase)) || !roots.Any(r => PathGuard.IsWithin(r, folder)))
        {
            return false;
        }

        if (s_neverTouch.Contains(Key(PathGuard.FileName(folder))))
        {
            return false;
        }

        // Outro programa instalado mora nessa pasta, dentro dela ou acima dela.
        return !others.Any(o => string.Equals(o, folder, StringComparison.OrdinalIgnoreCase)
            || PathGuard.IsWithin(folder, o)
            || PathGuard.IsWithin(o, folder))
            && fileSystem.DirectoryExists(folder);
    }

    private IEnumerable<string> SafeDirectories(string folder)
    {
        try
        {
            return fileSystem.DirectoryExists(folder) ? [.. fileSystem.EnumerateDirectories(folder)] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private long SizeOf(string folder)
    {
        try
        {
            return fileSystem.EnumerateFiles(folder, "*", recursive: true).Sum(f => f.Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
