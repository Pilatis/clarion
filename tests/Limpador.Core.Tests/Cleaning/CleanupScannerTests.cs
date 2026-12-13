using Limpador.Core.Cleaning;

namespace Limpador.Core.Tests.Cleaning;

public class CleanupScannerTests
{
    private const string Temp = @"C:\Users\ana\AppData\Local\Temp";

    private static CleanupCategory TempCategory(TimeSpan minimumAge = default, string root = Temp) => new()
    {
        Id = "test.temp",
        Name = "Temp",
        Description = "",
        Group = CategoryGroup.Windows,
        Targets = [new DirectoryTarget(root, MinimumAge: minimumAge)],
    };

    [Fact]
    public async Task Soma_arquivos_da_pasta_e_subpastas()
    {
        var ctx = new CleanupTestContext();
        ctx.Files
            .AddFile(Temp + @"\a.tmp", 100, CleanupTestContext.DaysAgo(3))
            .AddFile(Temp + @"\sub\b.tmp", 250, CleanupTestContext.DaysAgo(3));

        var result = Assert.Single(await ctx.Scanner.ScanAsync([TempCategory()]));

        Assert.Equal(350, result.TotalBytes);
        Assert.Equal(2, result.ItemCount);
        Assert.True(result.CanClean);
    }

    [Fact]
    public async Task Ignora_arquivos_mais_novos_que_a_idade_minima()
    {
        var ctx = new CleanupTestContext();
        ctx.Files
            .AddFile(Temp + @"\velho.tmp", 100, CleanupTestContext.DaysAgo(2))
            .AddFile(Temp + @"\novo.tmp", 999, CleanupTestContext.Now.AddHours(-1));

        var result = Assert.Single(await ctx.Scanner.ScanAsync([TempCategory(TimeSpan.FromHours(24))]));

        Assert.Equal(100, result.TotalBytes);
    }

    [Fact]
    public async Task Nunca_analisa_uma_pasta_protegida()
    {
        var ctx = new CleanupTestContext();
        ctx.Files.AddFile(@"C:\Users\ana\Documents\tese.docx", 5000, CleanupTestContext.DaysAgo(10));

        var result = Assert.Single(await ctx.Scanner.ScanAsync([TempCategory(root: @"C:\Users\ana\Documents")]));

        Assert.Empty(result.Files);
    }

    [Fact]
    public async Task Marca_categoria_bloqueada_quando_o_navegador_esta_aberto()
    {
        var ctx = new CleanupTestContext();
        ctx.Files.AddFile(Temp + @"\a.tmp", 100, CleanupTestContext.DaysAgo(3));
        ctx.Processes.Running.Add("chrome");
        var category = TempCategory() with { BlockingProcesses = ["chrome"] };

        var result = Assert.Single(await ctx.Scanner.ScanAsync([category]));

        Assert.Equal(["chrome"], result.RunningBlockers);
        Assert.False(result.CanClean);
    }

    [Fact]
    public async Task Categoria_de_administrador_sem_elevacao_nao_pode_ser_limpa()
    {
        var ctx = new CleanupTestContext();
        ctx.Files.AddFile(Temp + @"\a.tmp", 100, CleanupTestContext.DaysAgo(3));
        var category = TempCategory() with { RequiresAdministrator = true };

        var result = Assert.Single(await ctx.Scanner.ScanAsync([category]));

        Assert.True(result.NeedsElevation);
        Assert.False(result.CanClean);
    }

    [Fact]
    public async Task Lixeira_entra_no_total()
    {
        var ctx = new CleanupTestContext();
        ctx.RecycleBin.Content = new RecycleBinInfo(4096, 3);
        var category = new CleanupCategory
        {
            Id = "bin", Name = "Lixeira", Description = "", Group = CategoryGroup.Windows,
            Targets = [new RecycleBinTarget()],
        };

        var result = Assert.Single(await ctx.Scanner.ScanAsync([category]));

        Assert.Equal(4096, result.TotalBytes);
        Assert.Equal(3, result.ItemCount);
    }

    [Fact]
    public async Task Analise_nao_apaga_nada()
    {
        var ctx = new CleanupTestContext();
        ctx.Files.AddFile(Temp + @"\a.tmp", 100, CleanupTestContext.DaysAgo(3));

        await ctx.Scanner.ScanAsync([TempCategory()]);

        Assert.Empty(ctx.Files.DeletedFiles);
        Assert.Equal(0, ctx.RecycleBin.EmptyCalls);
    }
}
