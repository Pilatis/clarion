namespace Clarion.Core.Hardware;

/// <summary>Por que a temperatura do processador aparece ou não.</summary>
public enum ProcessorHeatState
{
    /// <summary>O driver funciona, mas este processador não respondeu.</summary>
    Silent,
    Reading,

    /// <summary>Falta o driver que lê o sensor.</summary>
    DriverMissing,

    /// <summary>O driver está instalado e não respondeu: costuma faltar reiniciar o PC.</summary>
    DriverStopped,

    /// <summary>Só administradores podem falar com o driver.</summary>
    NeedsAdministrator,

    /// <summary>Este Windows não aceita o driver.</summary>
    Unsupported,
}

/// <summary>O processador agora.</summary>
/// <remarks>
/// <para><see cref="MaximumC"/>: o limite do próprio processador, quando ele informa.</para>
/// <para><see cref="CanRemoveDriver"/>: foi o Clarion que instalou o driver.</para>
/// </remarks>
public sealed record ProcessorStatus(ProcessorHeatState Heat, int? TemperatureC = null, int? MaximumC = null, bool CanRemoveDriver = false)
{
    /// <summary>Processadores atuais trabalham perto do limite por projeto: menos que isso seria alarme falso.</summary>
    public const int UsualHotAt = 95;

    private const int BelowMaximum = 5;

    /// <summary>Um pico é normal. Só o calor que dura merece aviso.</summary>
    public static readonly TimeSpan HotSustain = TimeSpan.FromMinutes(10);

    /// <summary>Mais que isso entre duas leituras quer dizer que o PC dormiu.</summary>
    private static readonly TimeSpan s_gap = TimeSpan.FromMinutes(12);

    public int Limit => MaximumC is { } maximum and >= 70 and <= 115 ? maximum - BelowMaximum : UsualHotAt;

    public bool IsHot => TemperatureC >= Limit;

    /// <summary>Desde quando está quente sem parar.</summary>
    public DateTimeOffset? HotSince { get; init; }

    public bool IsHotForLong { get; init; }

    public PartState State => TemperatureC is null ? PartState.Unknown : IsHotForLong ? PartState.Attention : PartState.Good;

    /// <summary>Liga esta leitura à anterior para saber há quanto tempo o calor dura.</summary>
    public ProcessorStatus After(HardwareSnapshot previous, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(previous);
        if (!IsHot)
        {
            return this with { HotSince = null, IsHotForLong = false };
        }

        var since = now - previous.When <= s_gap ? previous.Processor?.HotSince ?? now : now;
        return this with { HotSince = since, IsHotForLong = now - since >= HotSustain };
    }

    /// <summary>
    /// Escolhe, entre os sensores de temperatura do processador, o que vale para ele todo. Sem um sensor
    /// geral, vale o núcleo mais quente.
    /// </summary>
    public static (int? Now, int? Maximum) FromSensors(IEnumerable<KeyValuePair<string, float?>> sensors)
    {
        ArgumentNullException.ThrowIfNull(sensors);
        const string distance = " Distance to TjMax";
        var known = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (var (name, value) in sensors)
        {
            if (value is { } celsius && float.IsFinite(celsius))
            {
                known.TryAdd(name, celsius);
            }
        }

        // Quanto falta para o limite não é temperatura; "Tctl" sozinho tem uma folga somada pela AMD.
        var real = known.Where(s => !s.Key.EndsWith(distance, StringComparison.Ordinal) && s.Key is not ("Core Average" or "Core (Tctl)")
            && Temperature.Plausible((int)MathF.Round(s.Value)) is not null).ToDictionary();
        float? chosen = null;
        foreach (var name in (string[])["CPU Package", "Core (Tdie)", "Core (Tctl/Tdie)", "Core Max"])
        {
            if (real.TryGetValue(name, out var general))
            {
                chosen = general;
                break;
            }
        }

        chosen ??= real.Count > 0 ? real.Values.Max() : null;
        var limits = real.Where(s => known.ContainsKey(s.Key + distance)).Select(s => s.Value + known[s.Key + distance]).ToList();
        return (chosen is { } now ? (int)MathF.Round(now) : null, limits.Count > 0 ? (int)MathF.Round(limits.Min()) : null);
    }
}
