using Clarion.Core.Updates;

namespace Clarion.Core.Tests;

public class UpdateCheckTests
{
    private const string Digest = "sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789ABCDEF";

    private static string Release(string tag = "v0.2.0", string asset = "Clarion-Setup-0.2.0.exe", string? digest = Digest,
        string url = "https://github.com/Pilatis/clarion/releases/download/v0.2.0/Clarion-Setup-0.2.0.exe", bool prerelease = false)
    {
        var digestJson = digest is null ? "null" : $"\"{digest}\"";
        return $$"""
            {
              "tag_name": "{{tag}}", "name": "Clarion 0.2", "body": "Novidades\n- Atualização automática",
              "draft": false, "prerelease": {{(prerelease ? "true" : "false")}},
              "html_url": "https://github.com/Pilatis/clarion/releases/tag/{{tag}}",
              "assets": [
                { "name": "notas.txt", "browser_download_url": "https://github.com/x/notas.txt", "size": 10, "digest": "{{Digest}}" },
                { "name": "{{asset}}", "browser_download_url": "{{url}}", "size": 70000000, "digest": {{digestJson}} }
              ]
            }
            """;
    }

    [Fact]
    public void Finds_a_newer_version_with_a_checkable_installer()
    {
        var update = UpdateCheck.Evaluate(Release(), new Version(0, 1, 0));

        Assert.NotNull(update);
        Assert.Equal(new Version(0, 2, 0), update.Version);
        Assert.Equal("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", update.Sha256);
        Assert.Equal(70_000_000, update.Size);
        Assert.Contains("Atualização automática", update.Notes, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("v0.1.0")]
    [InlineData("v0.0.9")]
    [InlineData("sem-versao")]
    public void Ignores_same_or_older_versions(string tag)
    {
        Assert.Null(UpdateCheck.Evaluate(Release(tag: tag), new Version(0, 1, 0)));
    }

    [Fact]
    public void Never_accepts_an_installer_it_cannot_check()
    {
        Assert.Null(UpdateCheck.Evaluate(Release(digest: null), new Version(0, 1, 0)));
        Assert.Null(UpdateCheck.Evaluate(Release(digest: "md5:abc"), new Version(0, 1, 0)));
        Assert.Null(UpdateCheck.Evaluate(Release(url: "https://exemplo.com/Clarion-Setup-0.2.0.exe"), new Version(0, 1, 0)));
        Assert.Null(UpdateCheck.Evaluate(Release(url: "http://github.com/Clarion-Setup-0.2.0.exe"), new Version(0, 1, 0)));
        Assert.Null(UpdateCheck.Evaluate(Release(asset: "outro.exe"), new Version(0, 1, 0)));
        Assert.Null(UpdateCheck.Evaluate(Release(prerelease: true), new Version(0, 1, 0)));
        Assert.Null(UpdateCheck.Evaluate("não é json", new Version(0, 1, 0)));
    }

    [Theory]
    [InlineData("v1.2.3", 1, 2, 3)]
    [InlineData("0.2", 0, 2, 0)]
    [InlineData("Clarion 10", 10, 0, 0)]
    public void Reads_version_numbers(string text, int major, int minor, int patch)
    {
        Assert.Equal(new Version(major, minor, patch), UpdateCheck.ParseVersion(text));
    }

    [Fact]
    public void Checks_once_a_day()
    {
        var now = new DateTime(2026, 12, 28, 10, 0, 0);
        Assert.True(UpdateCheck.IsDue(null, now));
        Assert.False(UpdateCheck.IsDue(now.AddHours(-3), now));
        Assert.True(UpdateCheck.IsDue(now.AddDays(-1), now));
    }
}
