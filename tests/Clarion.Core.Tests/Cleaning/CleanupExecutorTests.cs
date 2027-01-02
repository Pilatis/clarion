using Clarion.Core.Cleaning;
using Clarion.Core.IO;

namespace Clarion.Core.Tests.Cleaning;

public class CleanupExecutorTests
{
    private const string Temp = @"C:\Users\ana\AppData\Local\Temp";

    private static readonly CleanupCategory s_temp = new()
    {
        Id = "test.temp",
        Name = "Temp",
        Description = "",
        Group = CategoryGroup.Windows,
        Targets = [new DirectoryTarget(Temp)],
    };

    private static async Task<(CleanupTestContext Ctx, IReadOnlyList<CategoryScanResult> Scan)> ScannedAsync(
        Action<CleanupTestContext> arrange,
        params CleanupCategory[] categories)
    {
        var ctx = new CleanupTestContext();
        arrange(ctx);
        var scan = await ctx.Scanner.ScanAsync(categories.Length == 0 ? [s_temp] : categories);
        return (ctx, scan);
    }

    [Fact]
    public async Task Apaga_somente_categorias_selecionadas()
    {
        var other = s_temp with { Id = "outra", Targets = [new DirectoryTarget(@"C:\Users\ana\AppData\Local\CrashDumps")] };
        var (ctx, scan) = await ScannedAsync(
            c => c.Files
                .AddFile(Temp + @"\a.tmp", 100, CleanupTestContext.DaysAgo(3))
                .AddFile(@"C:\Users\ana\AppData\Local\CrashDumps\app.dmp", 900, CleanupTestContext.DaysAgo(3)),
            s_temp,
            other);

        var report = await ctx.Executor.ExecuteAsync(CleanupPlan.From(scan, ["test.temp"]));

        Assert.Equal(100, report.FreedBytes);
        Assert.True(ctx.Files.Contains(@"C:\Users\ana\AppData\Local\CrashDumps\app.dmp"));
        Assert.False(ctx.Files.Contains(Temp + @"\a.tmp"));
    }

    [Fact]
    public async Task Arquivo_em_uso_e_pulado_e_relatado()
    {
        var (ctx, scan) = await ScannedAsync(c => c.Files
            .AddFile(Temp + @"\livre.tmp", 100, CleanupTestContext.DaysAgo(3))
            .AddFile(Temp + @"\preso.tmp", 200, CleanupTestContext.DaysAgo(3))
            .Lock(Temp + @"\preso.tmp"));

        var report = await ctx.Executor.ExecuteAsync(CleanupPlan.From(scan, ["test.temp"]));

        Assert.Equal(100, report.FreedBytes);
        var skipped = Assert.Single(report.Categories[0].Skipped);
        Assert.Equal(DeleteOutcome.InUse, skipped.Reason);
    }

    [Fact]
    public async Task Arquivo_modificado_depois_da_analise_nao_e_apagado()
    {
        var (ctx, scan) = await ScannedAsync(c => c.Files.AddFile(Temp + @"\a.tmp", 100, CleanupTestContext.DaysAgo(3)));
        ctx.Files.Touch(Temp + @"\a.tmp", CleanupTestContext.Now);

        var report = await ctx.Executor.ExecuteAsync(CleanupPlan.From(scan, ["test.temp"]));

        Assert.Equal(0, report.FreedBytes);
        Assert.True(ctx.Files.Contains(Temp + @"\a.tmp"));
    }

    [Fact]
    public async Task Pasta_trocada_por_um_atalho_depois_da_analise_nao_e_seguida()
    {
        // Como administrador, seguir o atalho apagaria arquivos de outra pasta.
        var (ctx, scan) = await ScannedAsync(c => c.Files
            .AddFile(Temp + @"\app\cache\a.tmp", 100, CleanupTestContext.DaysAgo(3))
            .AddFile(Temp + @"\b.tmp", 50, CleanupTestContext.DaysAgo(3)));
        ctx.Files.ReplaceWithLink(Temp + @"\app");

        var report = await ctx.Executor.ExecuteAsync(CleanupPlan.From(scan, ["test.temp"]));

        Assert.Equal(50, report.FreedBytes);
        Assert.True(ctx.Files.Contains(Temp + @"\app\cache\a.tmp"));
        Assert.Equal(DeleteOutcome.AccessDenied, Assert.Single(report.Categories[0].Skipped).Reason);
    }

    [Fact]
    public async Task Cancelar_no_meio_para_e_diz_que_parou()
    {
        using var cancel = new CancellationTokenSource();
        var (ctx, scan) = await ScannedAsync(c =>
        {
            for (var i = 0; i < 200; i++)
            {
                c.Files.AddFile(Temp + $@"\{i}.tmp", 1, CleanupTestContext.DaysAgo(3));
            }
        });

        var stopped = await ctx.Executor.ExecuteAsync(CleanupPlan.From(scan, ["test.temp"]), new StopAtFirst(cancel), cancel.Token);
        var finished = await ctx.Executor.ExecuteAsync(CleanupPlan.From(scan, ["test.temp"]));

        Assert.True(stopped.Interrupted);
        Assert.InRange(stopped.DeletedItems, 1, 199);
        Assert.False(finished.Interrupted);
    }

    private sealed class StopAtFirst(CancellationTokenSource cancel) : IProgress<CleanupProgress>
    {
        public void Report(CleanupProgress value) => cancel.Cancel();
    }

    [Fact]
    public async Task Navegador_aberto_na_hora_de_limpar_cancela_a_categoria()
    {
        var category = s_temp with { BlockingProcesses = ["chrome"] };
        var (ctx, scan) = await ScannedAsync(c => c.Files.AddFile(Temp + @"\a.tmp", 100, CleanupTestContext.DaysAgo(3)), category);
        ctx.Processes.Running.Add("chrome");

        var report = await ctx.Executor.ExecuteAsync(CleanupPlan.From(scan, ["test.temp"]));

        Assert.Equal(0, report.FreedBytes);
        Assert.NotNull(report.Categories[0].SkippedReason);
        Assert.Empty(ctx.Files.DeletedFiles);
    }

    [Fact]
    public async Task Remove_subpastas_vazias_mas_nunca_a_raiz()
    {
        var (ctx, scan) = await ScannedAsync(c => c.Files.AddFile(Temp + @"\instalador\x\a.tmp", 100, CleanupTestContext.DaysAgo(3)));

        await ctx.Executor.ExecuteAsync(CleanupPlan.From(scan, ["test.temp"]));

        Assert.Contains(Temp + @"\instalador\x", ctx.Files.DeletedDirectories);
        Assert.Contains(Temp + @"\instalador", ctx.Files.DeletedDirectories);
        Assert.True(ctx.Files.DirectoryExists(Temp));
    }

    [Fact]
    public async Task Esvazia_a_lixeira_quando_selecionada()
    {
        var bin = new CleanupCategory
        {
            Id = "bin", Name = "Lixeira", Description = "", Group = CategoryGroup.Windows,
            Targets = [new RecycleBinTarget()],
        };
        var (ctx, scan) = await ScannedAsync(c => c.RecycleBin.Content = new RecycleBinInfo(5000, 2), bin);

        var report = await ctx.Executor.ExecuteAsync(CleanupPlan.From(scan, ["bin"]));

        Assert.Equal(1, ctx.RecycleBin.EmptyCalls);
        Assert.Equal(5000, report.FreedBytes);
    }

    [Fact]
    public void Plano_ignora_categorias_que_nao_podem_ser_limpas()
    {
        var blocked = new CategoryScanResult { Category = s_temp, RunningBlockers = ["chrome"] };

        var plan = CleanupPlan.From([blocked], ["test.temp"]);

        Assert.True(plan.IsEmpty);
    }
}
