namespace Clarion.Core.Security;

/// <summary>Por quanto tempo a proteção do Clarion fica desligada.</summary>
public enum PauseMode
{
    /// <summary>Ligada.</summary>
    None,
    OneHour,
    UntilRestart,
    UntilTurnedOn,
}

/// <summary>
/// O botão de ligar e desligar. Vale só para o que o Clarion vigia e avisa: o antivírus do Windows
/// não é desligado por aqui. <c>Until</c> só existe na pausa de uma hora; <c>BootTime</c> (quando o Windows
/// tinha ligado) só na pausa até reiniciar.
/// </summary>
public sealed record ProtectionPause(PauseMode Mode = PauseMode.None, DateTimeOffset? Until = null, DateTimeOffset? BootTime = null)
{
    // A hora em que o PC ligou é calculada pelo relógio, que o Windows acerta de vez em quando.
    private static readonly TimeSpan s_bootTolerance = TimeSpan.FromMinutes(2);

    public static ProtectionPause On { get; } = new();

    public static ProtectionPause Start(PauseMode mode, DateTimeOffset now, DateTimeOffset bootTime) => mode switch
    {
        PauseMode.OneHour => new(mode, Until: now.AddHours(1)),
        PauseMode.UntilRestart => new(mode, BootTime: bootTime),
        PauseMode.UntilTurnedOn => new(mode),
        _ => On,
    };

    /// <summary>true enquanto a proteção está desligada.</summary>
    public bool IsActive(DateTimeOffset now, DateTimeOffset bootTime) => Mode switch
    {
        // O segundo teste cobre o relógio atrasado depois da pausa: ela nunca passa de uma hora.
        PauseMode.OneHour => Until is { } until && now < until && until - now <= TimeSpan.FromHours(1),
        PauseMode.UntilRestart => BootTime is { } boot && bootTime <= boot + s_bootTolerance,
        PauseMode.UntilTurnedOn => true,
        _ => false,
    };
}
