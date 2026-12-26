using System.Globalization;
using System.Text.RegularExpressions;

namespace Clarion.Core.Programs;

/// <summary>
/// Transforma as chaves cruas do Registro na lista que aparece para a pessoa: tira componentes
/// do sistema, atualizações e entradas sem desinstalador, e junta repetidos (32 e 64 bits).
/// </summary>
public static partial class InstalledProgramReader
{
    public static IReadOnlyList<InstalledProgram> Read(IEnumerable<UninstallKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<InstalledProgram>();
        foreach (var key in keys)
        {
            if (Parse(key) is not { } program)
            {
                continue;
            }

            if (seen.Add($"{program.Name}|{program.Version}|{program.Publisher}"))
            {
                list.Add(program);
            }
        }

        return [.. list.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public static InstalledProgram? Parse(UninstallKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var name = Text(key, "DisplayName");
        var uninstall = Text(key, "UninstallString");
        if (name is null || uninstall is null)
        {
            return null;
        }

        if (Number(key, "SystemComponent") == 1
            || Text(key, "ParentKeyName") is not null
            || Text(key, "ReleaseType") is { } release && release.Contains("Update", StringComparison.OrdinalIgnoreCase)
            || Text(key, "ReleaseType") is { } hotfix && hotfix.Contains("Hotfix", StringComparison.OrdinalIgnoreCase)
            || KbUpdate().IsMatch(name))
        {
            return null;
        }

        var msi = Number(key, "WindowsInstaller") == 1;
        var sizeKb = Number(key, "EstimatedSize");
        return new InstalledProgram(
            key.KeyName,
            key.Scope,
            name,
            Text(key, "Publisher"),
            Text(key, "DisplayVersion"),
            ParseDate(Text(key, "InstallDate")),
            sizeKb is > 0 ? sizeKb * 1024 : null,
            CleanPath(Text(key, "InstallLocation")),
            CleanIcon(Text(key, "DisplayIcon")),
            msi ? MsiUninstall(uninstall, key.KeyName) : uninstall,
            msi);
    }

    /// <summary>O Windows grava a data como "20261226".</summary>
    public static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(value?.Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>"MsiExec.exe /I{GUID}" abre a tela de reparo; para desinstalar o certo é "/X{GUID}".</summary>
    public static string MsiUninstall(string command, string keyName)
    {
        ArgumentNullException.ThrowIfNull(command);
        var guid = MsiGuid().Match(command);
        var code = guid.Success ? guid.Value : MsiGuid().Match(keyName ?? string.Empty).Value;
        return code.Length > 0 ? $"MsiExec.exe /X{code}" : command;
    }

    /// <summary>"C:\App\app.exe,0" vira "C:\App\app.exe".</summary>
    public static string? CleanIcon(string? value)
    {
        var path = CleanPath(value);
        if (path is null)
        {
            return null;
        }

        var comma = path.LastIndexOf(',');
        if (comma > 2 && int.TryParse(path[(comma + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            path = path[..comma].Trim().Trim('"');
        }

        return path.Length > 0 ? path : null;
    }

    private static string? CleanPath(string? value)
    {
        var path = value?.Trim().Trim('"').Trim();
        return string.IsNullOrEmpty(path) ? null : path;
    }

    private static string? Text(UninstallKey key, string name) =>
        key.Values.TryGetValue(name, out var value) && value?.ToString() is { } text && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    private static long? Number(UninstallKey key, string name)
    {
        if (!key.Values.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        return value switch
        {
            int i => i,
            long l => l,
            uint u => u,
            _ => long.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null,
        };
    }

    [GeneratedRegex(@"\{[0-9A-Fa-f\-]{36}\}")]
    private static partial Regex MsiGuid();

    [GeneratedRegex(@"\(KB\d{6,}\)|^KB\d{6,}", RegexOptions.IgnoreCase)]
    private static partial Regex KbUpdate();
}
