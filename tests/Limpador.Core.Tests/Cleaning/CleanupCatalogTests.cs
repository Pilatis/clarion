namespace Limpador.Core.Tests.Cleaning;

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

        await ctx.Executor.ExecuteAsync(Limpador.Core.Cleaning.CleanupPlan.From(scan, [.. categories.Select(c => c.Id)]));

        Assert.False(ctx.Files.Contains(Chrome + @"\Default\Cache\Cache_Data\f_000001"));
        Assert.True(ctx.Files.Contains(Chrome + @"\Default\Bookmarks"));
        Assert.True(ctx.Files.Contains(Chrome + @"\Default\Login Data"));
    }
}
