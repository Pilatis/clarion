namespace Clarion.Core.Tests.Cleaning;

public class CleanupCatalogTests
{
    private const string Chrome = @"C:\Users\ana\AppData\Local\Google\Chrome\User Data";

    [Fact]
    public void Inclui_categorias_do_windows_sempre()
    {
        var categories = new CleanupTestContext().Catalog.Build();

        Assert.Contains(categories, c => c.Id == "windows.user-temp");
        Assert.Contains(categories, c => c.Id == "windows.recycle-bin");
        Assert.DoesNotContain(categories, c => c.Id.StartsWith("browser.", StringComparison.Ordinal));
    }

    [Fact]
    public void Descobre_perfis_do_chrome_instalado()
    {
        var ctx = new CleanupTestContext();
        ctx.Files
            .AddDirectory(Chrome + @"\Default")
            .AddDirectory(Chrome + @"\Profile 1")
            .AddDirectory(Chrome + @"\Crashpad");

        var cache = Assert.Single(ctx.Catalog.Build(), c => c.Id == "browser.chrome.cache");

        Assert.Equal(8, cache.Targets.Count);
        Assert.Equal(["chrome"], cache.BlockingProcesses);
    }

    [Fact]
    public void Historico_e_cookies_vem_desmarcados_e_com_aviso()
    {
        var ctx = new CleanupTestContext();
        ctx.Files.AddDirectory(Chrome + @"\Default");
        var categories = ctx.Catalog.Build();

        foreach (var id in new[] { "browser.chrome.history", "browser.chrome.cookies" })
        {
            var category = Assert.Single(categories, c => c.Id == id);
            Assert.False(category.SelectedByDefault);
            Assert.NotNull(category.Warning);
        }
    }

    [Fact]
    public async Task Limpar_cache_do_chrome_nao_toca_nos_favoritos()
    {
        var ctx = new CleanupTestContext();
        ctx.Files
            .AddFile(Chrome + @"\Default\Cache\Cache_Data\f_000001", 2048, CleanupTestContext.DaysAgo(1))
            .AddFile(Chrome + @"\Default\Bookmarks", 300, CleanupTestContext.DaysAgo(1))
            .AddFile(Chrome + @"\Default\Login Data", 300, CleanupTestContext.DaysAgo(1));
        var categories = ctx.Catalog.Build();
        var scan = await ctx.Scanner.ScanAsync(categories);

        await ctx.Executor.ExecuteAsync(Clarion.Core.Cleaning.CleanupPlan.From(scan, [.. categories.Select(c => c.Id)]));

        Assert.False(ctx.Files.Contains(Chrome + @"\Default\Cache\Cache_Data\f_000001"));
        Assert.True(ctx.Files.Contains(Chrome + @"\Default\Bookmarks"));
        Assert.True(ctx.Files.Contains(Chrome + @"\Default\Login Data"));
    }

    private const string Local = @"C:\Users\ana\AppData\Local";
    private const string Roaming = @"C:\Users\ana\AppData\Roaming";
    private const string Teams = Local + @"\Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView";

    [Theory]
    [InlineData("opera", @"\Opera Software\Opera Stable")]
    [InlineData("opera", @"\Opera Software\Opera Stable\Default")]
    [InlineData("opera-gx", @"\Opera Software\Opera GX Stable")]
    [InlineData("opera-gx", @"\Opera Software\Opera GX Stable\Default")]
    public async Task Limpar_o_opera_tira_so_o_cache(string key, string profile)
    {
        var ctx = new CleanupTestContext();
        string[] cache = [Local + profile + @"\Cache\Cache_Data\f_1", Roaming + profile + @"\GPUCache\data_1"];
        string[] kept = [Roaming + profile + @"\Login Data", Roaming + profile + @"\Bookmarks", Roaming + profile + @"\Local Storage\leveldb\1.ldb"];

        await CleanAsync(ctx, $"browser.{key}.cache", cache, kept);
    }

    [Fact]
    public async Task Limpar_o_discord_mantem_o_login()
    {
        var discord = Roaming + @"\discord";

        await CleanAsync(
            new CleanupTestContext(),
            "app.discord.cache",
            [discord + @"\Cache\Cache_Data\f_1", discord + @"\Code Cache\js\a", discord + @"\GPUCache\data_1"],
            [discord + @"\Local Storage\leveldb\1.ldb", discord + @"\settings.json", discord + @"\Network\Cookies"]);
    }

    [Theory]
    [InlineData("WV2Profile_tfw")]
    [InlineData("WV2Profile_tfl")]
    [InlineData("Default")]
    public async Task Limpar_o_teams_mantem_conversas_e_login(string profile)
    {
        var root = $@"{Teams}\{profile}";

        await CleanAsync(
            new CleanupTestContext(),
            "app.teams.cache",
            [root + @"\Cache\Cache_Data\f_1", root + @"\Code Cache\js\a"],
            [root + @"\IndexedDB\x\1.ldb", root + @"\Network\Cookies", root + @"\Service Worker\CacheStorage\a", Teams + @"\Local State"]);
    }

    [Fact]
    public async Task Limpar_a_placa_de_video_mantem_o_resto_da_nvidia()
    {
        const string low = @"C:\Users\ana\AppData\LocalLow\NVIDIA\PerDriverVersion\DXCache\a.bin";

        await CleanAsync(
            new CleanupTestContext(),
            "system.shaders",
            [Local + @"\D3DSCache\x\a.idx", Local + @"\NVIDIA\DXCache\b.bin", low],
            [Local + @"\NVIDIA\NvBackend\config.xml"]);
    }

    [Theory]
    [InlineData("app.spotify.cache")]
    [InlineData("system.shaders")]
    public void O_que_tem_efeito_colateral_vem_desmarcado_e_com_aviso(string id)
    {
        var ctx = new CleanupTestContext();
        ctx.Files.AddDirectory(Local + @"\Spotify").AddDirectory(Local + @"\D3DSCache");

        var category = Assert.Single(ctx.Catalog.Build(), c => c.Id == id);

        Assert.False(category.SelectedByDefault);
        Assert.NotNull(category.Warning);
    }

    [Fact]
    public void Programas_que_nao_estao_instalados_nao_aparecem()
    {
        var categories = new CleanupTestContext().Catalog.Build();

        Assert.DoesNotContain(categories, c => c.Id.StartsWith("app.", StringComparison.Ordinal) || c.Id == "system.shaders");
    }

    private static async Task CleanAsync(CleanupTestContext ctx, string id, string[] cache, string[] kept)
    {
        foreach (var path in cache.Concat(kept))
        {
            ctx.Files.AddFile(path, 100, CleanupTestContext.DaysAgo(1));
        }

        var category = Assert.Single(ctx.Catalog.Build(), c => c.Id == id);
        var scan = await ctx.Scanner.ScanAsync([category]);
        await ctx.Executor.ExecuteAsync(Clarion.Core.Cleaning.CleanupPlan.From(scan, [id]));

        Assert.All(cache, path => Assert.False(ctx.Files.Contains(path), path));
        Assert.All(kept, path => Assert.True(ctx.Files.Contains(path), path));
    }
}
