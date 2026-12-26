namespace Clarion.Core.Security;

public enum ScanKind
{
    Quick,
    Full,
}

/// <summary>
/// O programa de linha de comando do Defender. A lista de pedidos é fixa: nada digitado ou lido de
/// arquivo entra no comando, porque ele roda como administrador.
/// </summary>
public static class DefenderCommand
{
    public const string FileName = "MpCmdRun.exe";
    public const string CancelArguments = "-Scan -Cancel";

    public static string ScanArguments(ScanKind kind) => kind == ScanKind.Full ? "-Scan -ScanType 2" : "-Scan -ScanType 1";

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

    private static Version? ParseVersion(string name) => Version.TryParse(name.Split('-')[0], out var version) ? version : null;
}
