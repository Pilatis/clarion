namespace Clarion.Core.DiskUsage;

/// <summary>De onde um arquivo veio, quando o Windows registrou (arquivos baixados da internet).</summary>
/// <param name="Zone">Zona de segurança: 3 = internet, 2 = sites confiáveis, 1 = intranet, 0 = este PC.</param>
/// <param name="HostUrl">Endereço de onde o arquivo foi baixado.</param>
/// <param name="ReferrerUrl">Página que levou ao download.</param>
public sealed record DownloadOrigin(int? Zone, string? HostUrl, string? ReferrerUrl)
{
    public string ZoneName => Zone switch
    {
        0 => "Este computador",
        1 => "Rede local",
        2 => "Site confiável",
        3 => "Internet",
        4 => "Site restrito",
        _ => "Desconhecida",
    };
}

/// <summary>
/// Explica a origem de um arquivo: a qual programa ou pasta pessoal ele pertence (pelo caminho)
/// e, para arquivos baixados, o site de onde vieram (pela marca "Zone.Identifier" que o Windows
/// grava em cada download).
/// </summary>
public static class FileOrigin
{
    private static readonly (string Folder, string Description)[] s_personal =
    [
        ("Downloads", "Sua pasta Downloads: algo que você baixou"),
        ("Desktop", "Sua Área de Trabalho"),
        ("Documents", "Sua pasta Documentos"),
        ("Pictures", "Sua pasta Imagens"),
        ("Videos", "Sua pasta Vídeos"),
        ("Music", "Sua pasta Músicas"),
        ("OneDrive", "Sincronizado pelo OneDrive"),
    ];

    private static readonly (string Marker, string Description)[] s_known =
    [
        (@"\Docker\", "Dados do Docker (contêineres e imagens)"),
        (@"\.android\", "Emulador do Android (Android Studio)"),
        (@"\Android\Sdk\", "SDK do Android (Android Studio)"),
        (@"\Packages\CanonicalGroupLimited", "Linux do WSL (Ubuntu)"),
        (@"\wsl\", "Linux do WSL"),
        (@"\Steam\", "Jogos da Steam"),
        (@"\Epic Games\", "Jogos da Epic Games"),
        (@"\node_modules\", "Dependências de um projeto JavaScript (node_modules)"),
        (@"\.nuget\", "Pacotes do NuGet (.NET)"),
        (@"\Temp\", "Arquivos temporários"),
        (@"\$Recycle.Bin\", "Lixeira do Windows"),
        (@"\Windows\", "Sistema Windows"),
    ];

    /// <summary>Uma frase curta sobre a quem o arquivo pertence, pelo caminho.</summary>
    public static string Describe(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        foreach (var (marker, description) in s_known)
        {
            if (path.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return description;
            }
        }

        var parts = path.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var appData = Array.FindIndex(parts, p => p.Equals("AppData", StringComparison.OrdinalIgnoreCase));
        if (appData >= 0 && appData + 2 < parts.Length)
        {
            var program = parts[appData + 2];
            if (program.Equals("Programs", StringComparison.OrdinalIgnoreCase) && appData + 3 < parts.Length)
            {
                program = parts[appData + 3];
            }

            return $"Dados do programa {program}";
        }

        var programFiles = Array.FindIndex(parts, p => p.StartsWith("Program Files", StringComparison.OrdinalIgnoreCase));
        if (programFiles >= 0 && programFiles + 1 < parts.Length)
        {
            return $"Arquivos do programa {parts[programFiles + 1]}";
        }

        var users = Array.FindIndex(parts, p => p.Equals("Users", StringComparison.OrdinalIgnoreCase));
        if (users >= 0 && users + 2 < parts.Length)
        {
            foreach (var (folder, description) in s_personal)
            {
                if (parts[users + 2].Equals(folder, StringComparison.OrdinalIgnoreCase))
                {
                    return description;
                }
            }

            return $"Na sua pasta de usuário, em {parts[users + 2]}";
        }

        return parts.Length > 1 ? $"Na pasta {parts[^2]}" : "Na raiz do disco";
    }

    /// <summary>Lê o conteúdo de um "Zone.Identifier" (formato INI). Nulo se não houver nada útil.</summary>
    public static DownloadOrigin? ParseZoneIdentifier(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        int? zone = null;
        string? host = null;
        string? referrer = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0)
            {
                continue;
            }

            var key = line[..equals].Trim();
            var value = line[(equals + 1)..].Trim();
            if (key.Equals("ZoneId", StringComparison.OrdinalIgnoreCase) && int.TryParse(value, out var id))
            {
                zone = id;
            }
            else if (key.Equals("HostUrl", StringComparison.OrdinalIgnoreCase) && value.Length > 0)
            {
                host = value;
            }
            else if (key.Equals("ReferrerUrl", StringComparison.OrdinalIgnoreCase) && value.Length > 0)
            {
                referrer = value;
            }
        }

        return zone is null && host is null && referrer is null ? null : new DownloadOrigin(zone, host, referrer);
    }
}
