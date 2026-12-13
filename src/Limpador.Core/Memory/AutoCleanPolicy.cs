namespace Limpador.Core.Memory;

/// <summary>
/// Decide quando a limpeza automática deve rodar: por limite de uso, por agenda,
/// ou pelos dois, sempre respeitando um intervalo mínimo entre limpezas.
/// </summary>
public sealed record AutoCleanPolicy
{
    public bool ThresholdEnabled { get; init; }

    /// <summary>Limpa quando o uso passar desta porcentagem.</summary>
    public double ThresholdPercent { get; init; } = 80;

    /// <summary>Tempo mínimo entre duas limpezas automáticas.</summary>
    public TimeSpan Cooldown { get; init; } = TimeSpan.FromMinutes(5);

    public bool ScheduleEnabled { get; init; }

    public TimeSpan ScheduleInterval { get; init; } = TimeSpan.FromHours(1);

    /// <param name="snapshot">A leitura atual.</param>
    /// <param name="lastClean">Quando foi a última limpeza, se houve.</param>
    /// <param name="scheduleStart">Referência da agenda quando ainda não houve limpeza.</param>
    public AutoCleanReason? Evaluate(MemorySnapshot snapshot, DateTimeOffset? lastClean, DateTimeOffset scheduleStart)
    {
        if (lastClean is not null && snapshot.Timestamp - lastClean.Value < Cooldown)
        {
            return null;
        }

        if (ThresholdEnabled && snapshot.UsedPercent >= ThresholdPercent)
        {
            return AutoCleanReason.Threshold;
        }

        var reference = lastClean ?? scheduleStart;
        if (ScheduleEnabled && snapshot.Timestamp - reference >= ScheduleInterval)
        {
            return AutoCleanReason.Schedule;
        }

        return null;
    }
}

public enum AutoCleanReason
{
    Manual,
    Threshold,
    Schedule,
}
