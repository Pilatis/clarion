namespace Clarion.Core.Security;

/// <summary>O que aconteceu com um achado do Defender.</summary>
public enum DetectionStatus
{
    Unknown,

    /// <summary>Achado, mas ainda não resolvido.</summary>
    Pending,
    Cleaned,
    Quarantined,
    Removed,
    Allowed,
    Blocked,
}

/// <summary>Um achado registrado pelo Defender.</summary>
public sealed record ThreatDetection(string ThreatName, string? Path, DetectionStatus Status, DateTimeOffset? When)
{
    public string? FileName => Path is null ? null : Path[(Path.LastIndexOfAny(['\\', '/']) + 1)..];

    /// <summary>Traduz o número que o Defender usa (ThreatStatusID).</summary>
    public static DetectionStatus ParseStatus(int id) => id switch
    {
        1 => DetectionStatus.Pending,
        2 => DetectionStatus.Cleaned,
        3 => DetectionStatus.Quarantined,
        4 => DetectionStatus.Removed,
        5 => DetectionStatus.Allowed,
        6 => DetectionStatus.Blocked,
        >= 100 and <= 107 => DetectionStatus.Pending, // tentou resolver e não conseguiu
        _ => DetectionStatus.Unknown,
    };
}

/// <summary>Explica em português o tipo que vem no nome da ameaça (ex.: "Trojan:Win32/...").</summary>
public static class ThreatNames
{
    public static string Describe(string? threatName)
    {
        var separator = threatName?.IndexOf(':', StringComparison.Ordinal) ?? -1;
        var kind = separator > 0 ? threatName![..separator].ToUpperInvariant() : string.Empty;
        return kind switch
        {
            "TROJAN" or "TROJANDOWNLOADER" or "TROJANDROPPER" or "TROJANCLICKER" or "TROJANPROXY" => "Cavalo de Troia",
            "TROJANSPY" or "SPYWARE" or "MONITORINGTOOL" => "Programa espião",
            "PWS" => "Ladrão de senhas",
            "RANSOM" => "Sequestrador de arquivos",
            "VIRUS" => "Vírus",
            "WORM" => "Vírus que se espalha sozinho",
            "BACKDOOR" => "Acesso remoto escondido",
            "EXPLOIT" => "Ataque a uma falha do Windows ou de um programa",
            "HACKTOOL" => "Ferramenta de invasão ou ativador",
            "ADWARE" or "BROWSERMODIFIER" => "Propaganda indesejada",
            "PUA" or "PUADLMANAGER" or "PUABUNDLER" or "PUAADVERTISING" or "SOFTWAREBUNDLER" or "MISLEADING" => "Programa indesejado",
            _ => "Ameaça",
        };
    }
}
