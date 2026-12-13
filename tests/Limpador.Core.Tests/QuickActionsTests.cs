using Limpador.Core.QuickActions;

namespace Limpador.Core.Tests;

public class CommandMatcherTests
{
    private static readonly QuickCommand[] s_commands =
    [
        new("inicio", "Ir para Início", "Páginas"),
        new("memoria", "Ir para Memória", "Páginas", "ram"),
        new("liberar", "Liberar memória agora", "Ações", "ram otimizar"),
        new("analisar", "Analisar lixo", "Ações", "limpar temporarios cache"),
        new("pesados", "Analisar arquivos pesados", "Ações", "disco espaco"),
    ];

    [Fact]
    public void Empty_query_keeps_the_original_order() =>
        Assert.Equal("inicio", CommandMatcher.Rank("", s_commands)[0].Id);

    [Fact]
    public void Ignores_accents_and_case() =>
        Assert.Equal("memoria", CommandMatcher.Rank("IR PARA MEMORIA", s_commands)[0].Id);

    [Fact]
    public void Title_start_beats_word_start()
    {
        var ranked = CommandMatcher.Rank("lib", s_commands);
        Assert.Equal("liberar", ranked[0].Id);
    }

    [Fact]
    public void Finds_by_keyword() => Assert.Contains(CommandMatcher.Rank("cache", s_commands), c => c.Id == "analisar");

    [Fact]
    public void Accepts_skipped_letters() => Assert.Equal("liberar", CommandMatcher.Rank("lbmem", s_commands)[0].Id);

    [Fact]
    public void No_match_returns_empty() => Assert.Empty(CommandMatcher.Rank("xyz", s_commands));
}

public class UsageAlertsTests
{
    private static readonly DateTimeOffset s_t0 = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Memory_needs_to_stay_high()
    {
        var alerts = new UsageAlerts();
        Assert.Null(alerts.OnMemory(95, s_t0));
        Assert.Null(alerts.OnMemory(95, s_t0.AddSeconds(30)));
        Assert.NotNull(alerts.OnMemory(95, s_t0.AddSeconds(61)));
    }

    [Fact]
    public void A_dip_resets_the_wait()
    {
        var alerts = new UsageAlerts();
        alerts.OnMemory(95, s_t0);
        alerts.OnMemory(50, s_t0.AddSeconds(40));
        Assert.Null(alerts.OnMemory(95, s_t0.AddSeconds(70)));
    }

    [Fact]
    public void Memory_alert_respects_cooldown()
    {
        var alerts = new UsageAlerts();
        alerts.OnMemory(95, s_t0);
        Assert.NotNull(alerts.OnMemory(95, s_t0.AddMinutes(2)));
        Assert.Null(alerts.OnMemory(95, s_t0.AddMinutes(10)));
        Assert.NotNull(alerts.OnMemory(95, s_t0.AddMinutes(33)));
    }

    [Fact]
    public void Disk_alert_below_limit_with_cooldown()
    {
        const long gb = 1024L * 1024 * 1024;
        var alerts = new UsageAlerts();
        Assert.Null(alerts.OnDisk("C:", 50 * gb, 224 * gb, s_t0));
        var alert = alerts.OnDisk("C:", 8 * gb, 224 * gb, s_t0);
        Assert.NotNull(alert);
        Assert.Equal(UsageAlertKind.DiskLow, alert.Kind);
        Assert.Null(alerts.OnDisk("C:", 8 * gb, 224 * gb, s_t0.AddHours(1)));
        Assert.NotNull(alerts.OnDisk("C:", 8 * gb, 224 * gb, s_t0.AddHours(7)));
    }
}
