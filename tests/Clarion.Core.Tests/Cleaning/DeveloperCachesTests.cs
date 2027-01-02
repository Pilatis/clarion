using Clarion.Core.Cleaning;

namespace Clarion.Core.Tests.Cleaning;

public class DeveloperCachesTests
{
    private const string Profile = @"C:\Users\ana";
    private const string Local = Profile + @"\AppData\Local";
    private const string Roaming = Profile + @"\AppData\Roaming";

    /// <summary>Para cada categoria: um arquivo que sai e um vizinho que nunca pode sair.</summary>
    public static TheoryData<string, string, string> Places => new()
    {
        { "dev.npm.cache", Local + @"\npm-cache\_cacache\content-v2\sha512\aa\bb\1", Local + @"\npm-cache\_npx\1a2b\package.json" },
        { "dev.npm.cache", Local + @"\npm-cache\_logs\2026-12-01-debug-0.log", Roaming + @"\npm\node_modules\typescript\package.json" },
        { "dev.npm.cache", Roaming + @"\npm-cache\_cacache\index-v5\aa\bb\1", Profile + @"\.npmrc" },
        { "dev.npm.npx", Local + @"\npm-cache\_npx\1a2b\node_modules\cowsay\index.js", Local + @"\npm-cache\_cacache\content-v2\1" },
        { "dev.yarn.cache", Local + @"\Yarn\Cache\v6\npm-a-1.0.0\node_modules\a\index.js", Local + @"\Yarn\Data\global\package.json" },
        { "dev.yarn.berry", Local + @"\Yarn\Berry\cache\a-npm-1.0.0.zip", Local + @"\Yarn\Cache\v6\a\index.js" },
        { "dev.electron.cache", Local + @"\electron\Cache\aa\electron-v40.zip", Local + @"\electron\outro.txt" },
        { "dev.pip.cache", Local + @"\pip\Cache\http-v2\a\b\1", Roaming + @"\pip\pip.ini" },
        { "dev.nuget.cache", Local + @"\NuGet\v3-cache\a\list.dat", Profile + @"\.nuget\packages\a\1.0.0\lib\a.dll" },
        { "dev.nuget.packages", Profile + @"\.nuget\packages\a\1.0.0\lib\a.dll", Roaming + @"\NuGet\NuGet.Config" },
        { "dev.cargo.cache", Profile + @"\.cargo\registry\cache\index.crates.io-1\itoa-1.0.crate", Profile + @"\.cargo\bin\cargo.exe" },
        { "dev.cargo.cache", Profile + @"\.cargo\registry\cache\index.crates.io-1\b.crate", Profile + @"\.cargo\credentials.toml" },
        { "dev.go.cache", Local + @"\go-build\aa\aabb-d", Profile + @"\go\pkg\mod\x\go.mod" },
        { "dev.composer.cache", Local + @"\Composer\files\a\b\1.zip", Roaming + @"\Composer\auth.json" },
        { "dev.code.cache", Roaming + @"\Code\CachedData\abc\x.code", Roaming + @"\Code\User\settings.json" },
        { "dev.code.cache", Roaming + @"\Code\CachedExtensionVSIXs\a.vsix", Roaming + @"\Code\Backups\1\untitled\texto" },
        { "dev.cursor.cache", Roaming + @"\Cursor\Cache\Cache_Data\f_1", Roaming + @"\Cursor\User\globalStorage\state.vscdb" },
    };

    [Theory]
    [MemberData(nameof(Places))]
    public async Task Limpa_so_o_cache_da_ferramenta(string id, string cache, string kept)
    {
        var ctx = new CleanupTestContext();
        ctx.Files.AddFile(cache, 100, CleanupTestContext.DaysAgo(0)).AddFile(kept, 100, CleanupTestContext.DaysAgo(0));

        await ctx.Executor.ExecuteAsync(CleanupPlan.From(await ScanAsync(ctx, id), [id]));

        Assert.False(ctx.Files.Contains(cache), cache);
        Assert.True(ctx.Files.Contains(kept), kept);
    }

    /// <summary>
    /// A ferramenta confia no pacote enquanto a marca dele existe. Se a limpeza parar no meio, a marca
    /// já precisa ter saído, para o pacote incompleto ser baixado de novo em vez de usado.
    /// </summary>
    [Theory]
    [InlineData("dev.npm.npx", Local + @"\npm-cache\_npx\1a2b\node_modules\cowsay\", "package.json")]
    [InlineData("dev.yarn.cache", Local + @"\Yarn\Cache\v6\npm-a-1.0.0\node_modules\a\", ".yarn-metadata.json")]
    [InlineData("dev.nuget.packages", Profile + @"\.nuget\packages\a\1.0.0\", "a.1.0.0.nupkg.sha512")]
    public async Task A_marca_de_pacote_pronto_sai_primeiro(string id, string package, string marker)
    {
        var ctx = new CleanupTestContext();
        foreach (var name in new[] { "a.js", marker, "z.js" })
        {
            ctx.Files.AddFile(package + name, 100, CleanupTestContext.DaysAgo(0));
        }

        var scan = Assert.Single(await ScanAsync(ctx, id));

        Assert.Equal(package + marker, scan.Files[0].File.FullPath);
        Assert.Equal(3, scan.Files.Count);
        Assert.Equal(300, scan.TotalBytes);
    }

    [Theory]
    [InlineData("dev.npm.npx")]
    [InlineData("dev.yarn.berry")]
    [InlineData("dev.nuget.packages")]
    [InlineData("dev.go.cache")]
    public void O_que_atrapalha_o_proximo_uso_vem_desmarcado_e_com_aviso(string id)
    {
        var ctx = new CleanupTestContext();
        foreach (var place in Places)
        {
            ctx.Files.AddFile((string)((object[])place)[1], 1, CleanupTestContext.DaysAgo(0));
        }

        var category = Assert.Single(ctx.Catalog.Build(), c => c.Id == id);

        Assert.False(category.SelectedByDefault);
        Assert.NotNull(category.Warning);
    }

    [Fact]
    public async Task Com_o_node_aberto_os_programas_do_npx_ficam()
    {
        var ctx = new CleanupTestContext();
        ctx.Files
            .AddFile(Local + @"\npm-cache\_npx\1a2b\package.json", 1, CleanupTestContext.DaysAgo(0))
            .AddFile(Local + @"\npm-cache\_cacache\content-v2\1", 1, CleanupTestContext.DaysAgo(0));
        ctx.Processes.Running.Add("node");

        Assert.False(Assert.Single(await ScanAsync(ctx, "dev.npm.npx")).CanClean);
        Assert.True(Assert.Single(await ScanAsync(ctx, "dev.npm.cache")).CanClean);
    }

    [Fact]
    public void Quem_nao_programa_nao_ve_o_grupo()
    {
        var categories = new CleanupTestContext().Catalog.Build();

        Assert.DoesNotContain(categories, c => c.Group == CategoryGroup.Programacao);
    }

    private static async Task<IReadOnlyList<CategoryScanResult>> ScanAsync(CleanupTestContext ctx, string id) =>
        await ctx.Scanner.ScanAsync([Assert.Single(ctx.Catalog.Build(), c => c.Id == id)]);
}
