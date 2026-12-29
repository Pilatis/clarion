namespace Clarion.Core.Hardware;

/// <summary>Um disco com a última leitura e a conclusão.</summary>
/// <remarks><see cref="Asleep"/>: O HD está parado para economizar energia. A leitura é a de antes: ler agora o acordaria.</remarks>
public sealed record DiskStatus(DiskIdentity Disk, DiskReading? Reading, DiskVerdict Verdict, bool Asleep = false)
{
    public int HotAtC => DiskAssessment.HotAt(Disk, Reading);

    public static DiskStatus From(DiskIdentity disk, DiskReading? reading, bool asleep = false) =>
        new(disk, reading, DiskAssessment.Evaluate(disk, reading), asleep);
}

/// <summary>Uma placa de vídeo agora. Integradas ao processador não costumam informar temperatura.</summary>
/// <remarks><see cref="HotAtC"/>: A partir de quanto a própria placa reduz a velocidade.</remarks>
public sealed record GpuStatus(string Name, int? TemperatureC, int? HotAtC = null, int? FanRpm = null)
{
    public const int UsualHotAt = 88;

    public int Limit => HotAtC is { } own and >= 60 and <= 120 ? own : UsualHotAt;

    public PartState State => TemperatureC is not { } now ? PartState.Unknown : now >= Limit ? PartState.Attention : PartState.Good;
}

/// <summary>A bateria do notebook.</summary>
public sealed record BatteryStatus(long DesignedMilliwattHours, long FullMilliwattHours, int? Cycles, int? ChargePercent)
{
    /// <summary>Abaixo disso o notebook já dura bem menos do que quando novo.</summary>
    public const int WeakPercent = 60;

    /// <summary>Quanto ela ainda guarda perto do que guardava nova. Bateria nova pode passar um pouco de 100.</summary>
    public int? HealthPercent => DesignedMilliwattHours > 0 && FullMilliwattHours > 0
        ? (int)Math.Clamp(Math.Round(100.0 * FullMilliwattHours / DesignedMilliwattHours), 0, 100)
        : null;

    public PartState State => HealthPercent is not { } health ? PartState.Unknown : health < WeakPercent ? PartState.Attention : PartState.Good;
}

/// <summary>A saúde das peças num instante.</summary>
public sealed record HardwareSnapshot(
    DateTimeOffset When,
    IReadOnlyList<DiskStatus> Disks,
    IReadOnlyList<GpuStatus> Gpus,
    BatteryStatus? Battery,
    SystemSignals Signals)
{
    public static readonly HardwareSnapshot Empty = new(default, [], [], null, SystemSignals.Unavailable);

    /// <summary>Nulo até a primeira leitura.</summary>
    public ProcessorStatus? Processor { get; init; }

    public bool HasData => When != default;

    /// <summary>O disco em pior situação. Entre iguais, o do Windows vem primeiro.</summary>
    public DiskStatus? WorstDisk => Disks.OrderByDescending(d => d.Verdict.State).ThenBy(d => d.Disk.Number).FirstOrDefault();

    /// <summary>
    /// A situação dos discos, que é o que entra no índice de saúde do início: são eles que guardam os
    /// arquivos da pessoa.
    /// </summary>
    public PartState DiskState => WorstDisk?.Verdict.State ?? PartState.Unknown;

    /// <summary>A pior situação entre todas as peças que deram para ler.</summary>
    public PartState State
    {
        get
        {
            var worst = Disks.Select(d => d.Verdict.State).Concat(Gpus.Select(g => g.State)).Append(Battery?.State ?? PartState.Unknown).Append(Processor?.State ?? PartState.Unknown).Max();
            return worst < PartState.Attention && Signals.Count(SignalKind.DiskError, SignalKind.ProcessorError, SignalKind.MemoryError) > 0
                ? PartState.Attention
                : worst;
        }
    }

    /// <summary>A maior temperatura de disco agora.</summary>
    public DiskStatus? HottestDisk => Disks.Where(d => d.Reading?.TemperatureC is not null).MaxBy(d => d.Reading!.TemperatureC);

    /// <summary>O SSD com menos vida restante.</summary>
    public DiskStatus? MostWornDisk => Disks.Where(d => d.Reading?.LifePercent is not null).MinBy(d => d.Reading!.LifePercent);
}
