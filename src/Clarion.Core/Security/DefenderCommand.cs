using System.Text.RegularExpressions;

namespace Clarion.Core.Security;

public enum ScanKind
{
    Quick,
    Full,

    /// <summary>Um arquivo ou uma pasta que a pessoa escolheu.</summary>
    Custom,
}

/// <summary>
/// Os pedidos ao programa de linha de comando do Defender. Ele roda como administrador, então os
/// pedidos são fixos, e o caminho ou nome que entra em alguns deles é conferido antes.
/// </summary>
public static partial class DefenderCommand
{
    public const string FileName = "MpCmdRun.exe";
    public const string CancelArguments = "-Scan -Cancel";
    public const string UpdateArguments = "-SignatureUpdate";

    /// <summary>Remove as ameaças ativas. O programa de linha de comando não tem esse pedido, só o PowerShell do Windows.</summary>
    public const string RemoveThreatsScript = "-NoProfile -NonInteractive -Command \"try { Remove-MpThreat -ErrorAction Stop } catch { exit 1 }\"";

    /// <summary>Reinicia o PC e verifica antes de o Windows abrir.</summary>
    public const string OfflineScanScript = "-NoProfile -NonInteractive -Command \"try { Start-MpWDOScan -ErrorAction Stop } catch { exit 1 }\"";

    public static string ScanArguments(ScanKind kind) => kind switch
    {
        ScanKind.Quick => "-Scan -ScanType 1",
        ScanKind.Full => "-Scan -ScanType 2",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Esta verificação precisa de um caminho."),
    };

    /// <summary>Verifica um arquivo ou pasta; nulo se o caminho não pode ir num comando.</summary>
    public static string? ScanArguments(string path) => Quote(path) is { } quoted ? $"-Scan -ScanType 3 -File {quoted}" : null;

    /// <summary>
    /// Tira da quarentena, de preferência pelo caminho original (o nome da ameaça pode valer para
    /// vários arquivos). Nulo se nenhum dos dois serve.
    /// </summary>
    public static string? RestoreArguments(string? path, string threatName)
    {
        ArgumentNullException.ThrowIfNull(threatName);
        if (path is not null)
        {
            return Quote(path) is { } quoted ? $"-Restore -FilePath {quoted}" : null;
        }

        return ThreatNamePattern().IsMatch(threatName) ? $"-Restore -Name \"{threatName}\"" : null;
    }

    /// <summary>A pasta da versão mais nova entre as da plataforma do Defender (ex.: "4.18.26060.3008-0").</summary>
    public static string? NewestPlatform(IEnumerable<string> folderNames)
    {
        ArgumentNullException.ThrowIfNull(folderNames);
        return folderNames
            .Select(name => (Name: name, Version: ParseVersion(name)))
            .Where(item => item.Version is not null)
            .OrderByDescending(item => item.Version)
            .ThenByDescending(item => item.Name, StringComparer.Ordinal)
            .Select(item => item.Name)
            .FirstOrDefault();
    }

    /// <summary>Caminho completo entre aspas. A barra do fim é dobrada para não "escapar" a aspa.</summary>
    private static string? Quote(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!FullPathPattern().IsMatch(path) || path.Any(c => c is '"' or '*' or '?' or '<' or '>' or '|' || char.IsControl(c)))
        {
            return null;
        }

        return path.EndsWith('\\') ? $"\"{path}\\\"" : $"\"{path}\"";
    }

    private static Version? ParseVersion(string name) => Version.TryParse(name.Split('-')[0], out var version) ? version : null;

    // "C:\..." ou "\\servidor\..."
    [GeneratedRegex(@"^([A-Za-z]:\\|\\\\[^\\])")]
    private static partial Regex FullPathPattern();

    // Ex.: "Trojan:Win32/Wacatac.B!ml"
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9:/._!&+\-]{0,200}\z")]
    private static partial Regex ThreatNamePattern();
}
