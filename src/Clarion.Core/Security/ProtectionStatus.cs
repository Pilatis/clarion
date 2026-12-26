namespace Clarion.Core.Security;

/// <summary>A situação mostrada no cartão Proteção.</summary>
public enum ProtectionState
{
    /// <summary>Não deu para ler. Nunca é mostrado como "protegido".</summary>
    Unknown,
    Protected,

    /// <summary>A lista de vírus conhecidos está velha.</summary>
    Outdated,
    ThreatFound,

    /// <summary>Nenhum antivírus olhando o que é aberto.</summary>
    AntivirusOff,
    OtherAntivirus,

    /// <summary>A pessoa desligou o Clarion por um tempo.</summary>
    Paused,

    /// <summary>A pessoa desligou o Clarion até ligar de novo.</summary>
    TurnedOff,
}

/// <summary>Decide a situação a partir do que o Windows respondeu.</summary>
public static class ProtectionStatus
{
    /// <summary>Depois disso, a lista de vírus conta como velha (o Defender atualiza todo dia).</summary>
    public static readonly TimeSpan SignatureLimit = TimeSpan.FromDays(7);

    /// <summary>A situação do antivírus, sem contar se o Clarion está pausado.</summary>
    public static ProtectionState OfAntivirus(AntivirusReading? reading, DateTimeOffset now)
    {
        if (reading is null)
        {
            return ProtectionState.Unknown;
        }

        if (reading.Threats is { Count: > 0 })
        {
            return ProtectionState.ThreatFound;
        }

        if (reading.Defender is not { AntivirusEnabled: { } enabled } defender)
        {
            // Sem o Defender, só a Central de Segurança responde. Ela não diz qual antivírus é.
            return reading.WindowsHealth == AntivirusHealth.Poor ? ProtectionState.AntivirusOff : ProtectionState.Unknown;
        }

        if (!enabled || defender.IsPassive)
        {
            return reading.WindowsHealth switch
            {
                AntivirusHealth.Good => ProtectionState.OtherAntivirus,
                AntivirusHealth.Unknown => ProtectionState.Unknown,
                _ => ProtectionState.AntivirusOff,
            };
        }

        return defender.RealTimeEnabled switch
        {
            null => ProtectionState.Unknown,
            false => ProtectionState.AntivirusOff,
            _ when defender.SignaturesUpdated is { } updated && now - updated > SignatureLimit => ProtectionState.Outdated,
            _ => ProtectionState.Protected,
        };
    }

    /// <summary>A situação do cartão. Ameaça e antivírus desligado aparecem mesmo com o Clarion pausado.</summary>
    public static ProtectionState Evaluate(AntivirusReading? reading, ProtectionPause pause, DateTimeOffset now, DateTimeOffset bootTime)
    {
        ArgumentNullException.ThrowIfNull(pause);
        var state = OfAntivirus(reading, now);
        if (state is ProtectionState.ThreatFound or ProtectionState.AntivirusOff || !pause.IsActive(now, bootTime))
        {
            return state;
        }

        return pause.Mode == PauseMode.UntilTurnedOn ? ProtectionState.TurnedOff : ProtectionState.Paused;
    }
}
