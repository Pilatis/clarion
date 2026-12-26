using Clarion.Core.Health;
using Clarion.Core.Security;
using Clarion.Core.Settings;
using Clarion.Core.Startup;

namespace Clarion.Core.Tests.Security;

public sealed class ProtectionTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 26, 14, 20, 0, TimeSpan.FromHours(-3));
    private static readonly DateTimeOffset s_boot = s_now.AddHours(-5);

    private static AntivirusReading Reading(
        bool? enabled = true,
        bool? realTime = true,
        string? mode = "Normal",
        double signatureDays = 0.2,
        AntivirusHealth health = AntivirusHealth.Good,
        IReadOnlyList<ActiveThreat>? threats = null) =>
        new(health, new DefenderReading(enabled, realTime, mode, s_now.AddDays(-signatureDays), s_now.AddHours(-17)), threats ?? []);

    private static ProtectionState Of(AntivirusReading? reading) => ProtectionStatus.OfAntivirus(reading, s_now);

    [Fact]
    public void Defender_ligado_e_em_dia_e_protegido() => Assert.Equal(ProtectionState.Protected, Of(Reading()));

    [Fact]
    public void Sem_leitura_nunca_diz_protegido()
    {
        Assert.Equal(ProtectionState.Unknown, Of(null));
        Assert.Equal(ProtectionState.Unknown, Of(new AntivirusReading(AntivirusHealth.Good, null, null)));
        Assert.Equal(ProtectionState.Unknown, Of(Reading(enabled: null)));
        Assert.Equal(ProtectionState.Unknown, Of(Reading(realTime: null)));
    }

    [Fact]
    public void Tempo_real_desligado_e_antivirus_desligado() => Assert.Equal(ProtectionState.AntivirusOff, Of(Reading(realTime: false)));

    [Theory]
    [InlineData(false, "Not running")]
    [InlineData(true, "Passive Mode")]
    [InlineData(true, "SxS Passive Mode")]
    public void Outro_antivirus_ativo_nao_vira_alarme(bool enabled, string mode) =>
        Assert.Equal(ProtectionState.OtherAntivirus, Of(Reading(enabled: enabled, realTime: false, mode: mode)));

    [Theory]
    [InlineData(AntivirusHealth.Poor, ProtectionState.AntivirusOff)]
    [InlineData(AntivirusHealth.Snoozed, ProtectionState.AntivirusOff)]
    [InlineData(AntivirusHealth.Unknown, ProtectionState.Unknown)]
    public void Defender_desligado_depende_da_central_do_windows(AntivirusHealth health, ProtectionState expected) =>
        Assert.Equal(expected, Of(Reading(enabled: false, realTime: false, health: health)));

    [Fact]
    public void Lista_velha_avisa_depois_de_sete_dias()
    {
        Assert.Equal(ProtectionState.Protected, Of(Reading(signatureDays: 6.9)));
        Assert.Equal(ProtectionState.Outdated, Of(Reading(signatureDays: 7.1)));
    }

    [Fact]
    public void Ameaca_ativa_ganha_de_tudo_ate_da_pausa()
    {
        var reading = Reading(realTime: false, threats: [new("Trojan", @"C:\a.exe")]);
        Assert.Equal(ProtectionState.ThreatFound, ProtectionStatus.Evaluate(reading, new(PauseMode.UntilTurnedOn), s_now, s_boot));
    }

    [Fact]
    public void Pausa_de_uma_hora_volta_sozinha()
    {
        var pause = ProtectionPause.Start(PauseMode.OneHour, s_now, s_boot);
        Assert.Equal(ProtectionState.Paused, ProtectionStatus.Evaluate(Reading(), pause, s_now.AddMinutes(59), s_boot));
        Assert.Equal(ProtectionState.Protected, ProtectionStatus.Evaluate(Reading(), pause, s_now.AddMinutes(60), s_boot));
        Assert.False(pause.IsActive(s_now.AddDays(-2), s_boot)); // relógio atrasado não estica a pausa
    }

    [Fact]
    public void Pausa_ate_reiniciar_acaba_no_proximo_boot()
    {
        var pause = ProtectionPause.Start(PauseMode.UntilRestart, s_now, s_boot);
        Assert.True(pause.IsActive(s_now.AddHours(9), s_boot.AddSeconds(40))); // relógio acertado pelo Windows
        Assert.False(pause.IsActive(s_now.AddHours(9), s_now.AddHours(8)));
    }

    [Fact]
    public void Desligada_so_volta_quando_a_pessoa_liga()
    {
        var pause = ProtectionPause.Start(PauseMode.UntilTurnedOn, s_now, s_boot);
        Assert.Equal(ProtectionState.TurnedOff, ProtectionStatus.Evaluate(Reading(), pause, s_now.AddDays(30), s_now.AddDays(29)));
    }

    [Fact]
    public void Pausa_sobrevive_ao_arquivo_de_preferencias()
    {
        var file = Path.Combine(Path.GetTempPath(), $"clarion-{Guid.NewGuid():N}.json");
        try
        {
            var settings = new AppSettings { Protection = ProtectionPause.Start(PauseMode.OneHour, s_now, s_boot), KnownStartup = ["A"] };
            new JsonSettingsStore(file).Save(settings);
            var loaded = new JsonSettingsStore(file).Load();
            Assert.Equal(settings.Protection, loaded.Protection);
            Assert.Equal(["A"], loaded.KnownStartup!);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Avisa_uma_vez_por_mudanca()
    {
        var watch = new ProtectionWatch();
        Assert.Null(watch.OnState(ProtectionState.Protected));
        Assert.NotNull(watch.OnState(ProtectionState.AntivirusOff));
        Assert.Null(watch.OnState(ProtectionState.AntivirusOff));
        Assert.Null(watch.OnState(ProtectionState.Unknown)); // uma leitura que falhou não rearma o aviso
        Assert.Null(watch.OnState(ProtectionState.AntivirusOff));
        Assert.Null(watch.OnState(ProtectionState.Protected));
        Assert.NotNull(watch.OnState(ProtectionState.AntivirusOff));
    }

    private static StartupEntry Entry(string name, string path, bool enabled = true) =>
        new(name, path, path, StartupSource.UserRegistry, enabled);

    [Fact]
    public void Inicializacao_avisa_so_do_que_e_novo()
    {
        var discord = Entry("Discord", @"C:\Users\L\AppData\Local\Discord\app-1.0.9001\Discord.exe");
        var (known, added) = ProtectionWatch.CompareStartup(null, [discord]);
        Assert.Empty(added);

        var updated = Entry("Discord", @"C:\Users\L\AppData\Local\Discord\app-1.0.9002\Discord.exe");
        var strange = Entry("updater_x", @"C:\Users\L\AppData\Roaming\upx\updater_x.exe");
        (known, added) = ProtectionWatch.CompareStartup(known, [updated, strange, Entry("Desligado", "x.exe", enabled: false)]);
        Assert.Equal("updater_x", Assert.Single(added).Name);
        Assert.Contains("updater_x", ProtectionWatch.StartupAlert(added)!.Title, StringComparison.Ordinal);

        Assert.Empty(ProtectionWatch.CompareStartup(known, [updated, strange]).Added);
    }

    [Fact]
    public void Mesmo_nome_apontando_para_outro_programa_avisa()
    {
        var (known, _) = ProtectionWatch.CompareStartup(null, [Entry("Spotify", @"C:\Spotify\Spotify.exe")]);
        Assert.Single(ProtectionWatch.CompareStartup(known, [Entry("Spotify", @"C:\Temp\Spotify.exe")]).Added);
    }

    [Theory]
    [InlineData(@"file:_C:\Users\L\Downloads\fatura.pdf.exe", @"C:\Users\L\Downloads\fatura.pdf.exe")]
    [InlineData(@"containerfile:_C:\a.zip", @"C:\a.zip")]
    [InlineData(@"file:_C:\a.zip->dentro.exe", @"C:\a.zip")]
    [InlineData(@"regkey:_HKLM\Software\X", null)]
    [InlineData(null, null)]
    public void Le_o_caminho_da_ameaca(string? resource, string? expected) => Assert.Equal(expected, ThreatResource.ToPath(resource));

    [Fact]
    public void Escolhe_a_plataforma_mais_nova_do_defender()
    {
        Assert.Equal("4.18.26060.10-0", DefenderCommand.NewestPlatform(["4.18.26060.9-0", "4.18.26060.10-0", "Backup", "4.18.2008.9-0"]));
        Assert.Null(DefenderCommand.NewestPlatform(["Backup"]));
    }

    [Theory]
    [InlineData(ProtectionState.ThreatFound, 40, HealthLevel.Poor, HealthIssue.ThreatFound)]
    [InlineData(ProtectionState.AntivirusOff, 59, HealthLevel.Poor, HealthIssue.AntivirusOff)]
    [InlineData(ProtectionState.Outdated, 90, HealthLevel.Good, HealthIssue.AntivirusOutdated)]
    [InlineData(ProtectionState.Protected, 100, HealthLevel.Good, HealthIssue.None)]
    [InlineData(ProtectionState.Paused, 100, HealthLevel.Good, HealthIssue.None)]
    [InlineData(ProtectionState.Unknown, 100, HealthLevel.Good, HealthIssue.None)]
    public void Seguranca_conta_no_indice(ProtectionState state, int score, HealthLevel level, HealthIssue issue)
    {
        var report = HealthScore.Evaluate(new HealthInput(0.5, 40, 0, state));
        Assert.Equal(new HealthReport(score, level, issue), report);
    }
}
