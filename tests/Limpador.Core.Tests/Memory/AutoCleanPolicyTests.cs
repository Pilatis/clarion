using Limpador.Core.Memory;

namespace Limpador.Core.Tests.Memory;

public class AutoCleanPolicyTests
{
    private const ulong Gb = 1024UL * 1024 * 1024;
    private static readonly DateTimeOffset s_now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private static MemorySnapshot At(double usedPercent, DateTimeOffset? when = null) =>
        new(when ?? s_now, 100 * Gb, (ulong)((100 - usedPercent) * Gb));

    [Fact]
    public void Limpa_quando_passa_do_limite()
    {
        var policy = new AutoCleanPolicy { ThresholdEnabled = true, ThresholdPercent = 80 };

        Assert.Equal(AutoCleanReason.Threshold, policy.Evaluate(At(85), null, s_now));
        Assert.Null(policy.Evaluate(At(70), null, s_now));
    }

    [Fact]
    public void Respeita_o_intervalo_minimo_entre_limpezas()
    {
        var policy = new AutoCleanPolicy { ThresholdEnabled = true, ThresholdPercent = 80, Cooldown = TimeSpan.FromMinutes(5) };

        Assert.Null(policy.Evaluate(At(95), s_now.AddMinutes(-2), s_now));
        Assert.Equal(AutoCleanReason.Threshold, policy.Evaluate(At(95), s_now.AddMinutes(-6), s_now));
    }

    [Fact]
    public void Desligada_nunca_limpa()
    {
        var policy = new AutoCleanPolicy();

        Assert.Null(policy.Evaluate(At(99), null, s_now.AddDays(-1)));
    }

    [Fact]
    public void Agenda_limpa_depois_do_intervalo()
    {
        var policy = new AutoCleanPolicy { ScheduleEnabled = true, ScheduleInterval = TimeSpan.FromMinutes(30) };

        Assert.Null(policy.Evaluate(At(40), null, s_now.AddMinutes(-10)));
        Assert.Equal(AutoCleanReason.Schedule, policy.Evaluate(At(40), null, s_now.AddMinutes(-31)));
        Assert.Equal(AutoCleanReason.Schedule, policy.Evaluate(At(40), s_now.AddMinutes(-45), s_now.AddDays(-1)));
    }
}
