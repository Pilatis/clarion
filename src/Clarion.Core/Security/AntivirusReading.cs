namespace Clarion.Core.Security;

/// <summary>O que a Central de Segurança do Windows diz sobre o antivírus registrado, seja qual for.</summary>
public enum AntivirusHealth
{
    /// <summary>Não deu para ler.</summary>
    Unknown,
    Good,
    NotMonitored,
    Poor,
    Snoozed,
}

/// <summary>Uma ameaça que o Defender ainda considera ativa.</summary>
public sealed record ActiveThreat(string Name, string? Path)
{
    /// <summary>Só o nome do arquivo, para mostrar no cartão.</summary>
    public string? FileName => Path is null ? null : Path[(Path.LastIndexOfAny(['\\', '/']) + 1)..];
}

/// <summary>A situação do Microsoft Defender. Nulo no lugar de um valor quer dizer que ele não informou.</summary>
public sealed record DefenderReading(
    bool? AntivirusEnabled,
    bool? RealTimeEnabled,
    string? RunningMode,
    DateTimeOffset? SignaturesUpdated,
    DateTimeOffset? LastScan)
{
    /// <summary>Com outro antivírus instalado, o Defender fica em modo passivo e não protege em tempo real.</summary>
    public bool IsPassive => RunningMode is not null && RunningMode.Contains("Passive", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Tudo que foi lido do Windows numa consulta. O Defender é nulo se não respondeu, e a lista de
/// ameaças é nula se não pôde ser lida (diferente de vazia, que é "nenhuma ameaça").
/// </summary>
public sealed record AntivirusReading(
    AntivirusHealth WindowsHealth,
    DefenderReading? Defender,
    IReadOnlyList<ActiveThreat>? Threats);

/// <summary>Lê a situação do antivírus. Só consulta, nunca muda nada.</summary>
public interface IAntivirusSource
{
    AntivirusReading Read();

    /// <summary>O que o Defender já achou neste PC, do mais novo para o mais velho; nulo se não deu para ler.</summary>
    IReadOnlyList<ThreatDetection>? ReadDetections();
}

/// <summary>Tira o caminho do arquivo do formato em que o Defender descreve onde achou a ameaça.</summary>
public static class ThreatResource
{
    /// <summary>Ex.: <c>file:_C:\pasta\a.exe</c> ou <c>containerfile:_C:\a.zip</c>. Outros tipos (registro, processo) dão nulo.</summary>
    public static string? ToPath(string? resource)
    {
        if (string.IsNullOrWhiteSpace(resource))
        {
            return null;
        }

        foreach (var prefix in (string[])["file:_", "containerfile:_"])
        {
            if (resource.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                // Arquivo dentro de um pacote vem como "C:\a.zip->dentro.exe"; o que existe no disco é o pacote.
                var path = resource[prefix.Length..];
                var inside = path.IndexOf("->", StringComparison.Ordinal);
                return inside > 0 ? path[..inside] : path;
            }
        }

        return null;
    }
}
