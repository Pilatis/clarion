using System.Text.Json;
using System.Text.RegularExpressions;

namespace Clarion.Core.Updates;

/// <summary>Uma versão nova publicada no GitHub.</summary>
/// <param name="Version">Número da versão (ex.: 0.2.0).</param>
/// <param name="Title">Nome da versão.</param>
/// <param name="Notes">O que mudou (texto da versão no GitHub).</param>
/// <param name="DownloadUrl">Endereço do instalador.</param>
/// <param name="Size">Tamanho do instalador, em bytes.</param>
/// <param name="Sha256">Impressão digital SHA-256 do instalador, em hexadecimal minúsculo.</param>
/// <param name="PageUrl">Página da versão no GitHub.</param>
public sealed record UpdateInfo(Version Version, string Title, string Notes, Uri DownloadUrl, long Size, string Sha256, Uri PageUrl);

/// <summary>
/// Lê a última versão publicada nas Releases do GitHub e decide se vale atualizar.
///
/// Regras de segurança: só aceita instalador baixado do próprio GitHub (github.com ou
/// objects.githubusercontent.com), com nome "Clarion-Setup-*.exe" e com a impressão digital
/// SHA-256 informada pelo GitHub. Sem impressão digital, a versão é ignorada: o app nunca roda
/// um instalador que não conseguiu conferir. Versões de teste (pre-release) e rascunhos não contam.
/// </summary>
public static partial class UpdateCheck
{
    public const string Owner = "Pilatis";
    public const string Repository = "clarion";

    /// <summary>Endereço da API com a última versão publicada.</summary>
    public static Uri LatestReleaseApi { get; } = new($"https://api.github.com/repos/{Owner}/{Repository}/releases/latest");

    private static readonly string[] s_allowedHosts = ["github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com"];

    /// <summary>Lê "v0.2.0", "0.2" ou "Clarion 1.0.3" como versão (sempre com três partes).</summary>
    public static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var match = VersionPattern().Match(text);
        if (!match.Success)
        {
            return null;
        }

        var major = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var minor = match.Groups[2].Success ? int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        var patch = match.Groups[3].Success ? int.Parse(match.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        return new Version(major, minor, patch);
    }

    /// <summary>
    /// Lê a resposta da API do GitHub. Devolve a versão nova só se ela for maior que a atual e
    /// tiver um instalador conferível; senão, null.
    /// </summary>
    public static UpdateInfo? Evaluate(string releaseJson, Version current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (string.IsNullOrWhiteSpace(releaseJson))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(releaseJson);
            var root = doc.RootElement;
            if (Bool(root, "draft") || Bool(root, "prerelease"))
            {
                return null;
            }

            var version = ParseVersion(Text(root, "tag_name"));
            if (version is null || Normalize(version) <= Normalize(current))
            {
                return null;
            }

            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var asset in assets.EnumerateArray())
            {
                var name = Text(asset, "name") ?? string.Empty;
                if (!InstallerName().IsMatch(name))
                {
                    continue;
                }

                var url = Text(asset, "browser_download_url");
                var digest = ParseDigest(Text(asset, "digest"));
                if (digest is null || !Uri.TryCreate(url, UriKind.Absolute, out var download) || !IsTrustedHost(download))
                {
                    continue;
                }

                var size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0;
                var page = Uri.TryCreate(Text(root, "html_url"), UriKind.Absolute, out var p) && IsTrustedHost(p)
                    ? p
                    : new Uri($"https://github.com/{Owner}/{Repository}/releases");
                var title = Text(root, "name") is { Length: > 0 } t ? t : $"Clarion {version.ToString(3)}";
                return new UpdateInfo(version, title, (Text(root, "body") ?? string.Empty).Trim(), download, size, digest, page);
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>"sha256:ABC..." vira "abc..."; qualquer outro formato é recusado.</summary>
    public static string? ParseDigest(string? digest)
    {
        if (digest is null || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var hex = digest[7..].Trim().ToLowerInvariant();
        return hex.Length == 64 && hex.All(Uri.IsHexDigit) ? hex : null;
    }

    /// <summary>Só endereços https do próprio GitHub.</summary>
    public static bool IsTrustedHost(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        return uri.Scheme == Uri.UriSchemeHttps && s_allowedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Hora de procurar de novo? Uma vez por dia.</summary>
    public static bool IsDue(DateTime? lastCheck, DateTime now) => lastCheck is null || now - lastCheck.Value >= TimeSpan.FromHours(20);

    private static Version Normalize(Version v) => new(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Bool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    [GeneratedRegex(@"(\d+)(?:\.(\d+))?(?:\.(\d+))?", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"^Clarion-Setup-[0-9][0-9A-Za-z.\-]*\.exe$", RegexOptions.CultureInvariant)]
    private static partial Regex InstallerName();
}
