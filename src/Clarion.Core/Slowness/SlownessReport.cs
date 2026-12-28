using Clarion.Core.Hardware;

namespace Clarion.Core.Slowness;

/// <summary>As partes do PC que o diagnóstico confere, na ordem da tela.</summary>
public enum SlownessArea
{
    Processor,
    Memory,
    Disk,
    Startup,
    Internet,
}

/// <summary>Um motivo para o PC estar lento.</summary>
public enum SlownessKind
{
    /// <summary>Um programa, ou vários juntos, tomam o processador.</summary>
    ProcessorBusy,

    /// <summary>O processador trabalha abaixo da velocidade normal.</summary>
    ProcessorHeld,

    /// <summary>A economia de energia está ligada.</summary>
    PowerSaving,

    MemoryFull,
    DiskBusy,
    DiskFull,

    /// <summary>O disco do Windows avisa que pode parar.</summary>
    DiskFailing,

    /// <summary>O disco do Windows esquentou e reduz a velocidade para se proteger.</summary>
    DiskHot,

    /// <summary>O Windows está num HD, e ele não está dando conta.</summary>
    DiskIsHard,

    StartupHeavy,
    InternetDown,
    InternetUnstable,
}

/// <summary>O que o Clarion pode fazer sobre um motivo.</summary>
public enum SlownessFix
{
    None,
    FreeMemory,
    LowerPriority,
    EndProgram,
    SeeProcesses,
    CleanDisk,
    FindLargeFiles,
    ChooseStartup,
    BalancedPower,
    TestConnection,
    RepairConnection,
    SeeHardware,
}

/// <summary>Um motivo encontrado, sempre com uma medição por trás.</summary>
/// <param name="Kind">O motivo.</param>
/// <param name="Area">A parte do PC.</param>
/// <param name="IsStrong">Explica a lentidão sozinho. Falso: contribui, mas dá para conviver.</param>
/// <param name="Weight">Quanto pesa, de 0 a 100, para ordenar.</param>
/// <param name="Fix">O que resolve.</param>
/// <param name="OtherFix">Outro caminho, se houver.</param>
public sealed record SlownessReason(
    SlownessKind Kind, SlownessArea Area, bool IsStrong, double Weight, SlownessFix Fix = SlownessFix.None, SlownessFix OtherFix = SlownessFix.None)
{
    /// <summary>O programa responsável, quando um só se destaca.</summary>
    public ProgramLoad? Culprit { get; init; }

    /// <summary>Quem mais pesa neste motivo, do maior para o menor.</summary>
    public IReadOnlyList<ProgramLoad> Programs { get; init; } = [];
}

/// <summary>Como está uma parte do PC.</summary>
public enum CheckState
{
    NotMeasured,
    Good,
    Attention,
    Problem,
}

/// <summary>O resultado de uma parte do PC, com ou sem problema.</summary>
public sealed record SlownessCheck(SlownessArea Area, CheckState State);

/// <summary>A resposta: os motivos, do que mais pesa para o que menos pesa, e o que foi conferido.</summary>
public sealed record SlownessReport(SlownessReading Reading, IReadOnlyList<SlownessReason> Reasons, IReadOnlyList<SlownessCheck> Checks)
{
    public SlownessReason? Main => Reasons.Count > 0 ? Reasons[0] : null;

    /// <summary>Partes que não deu para medir: sem elas, "está tudo bem" não vale para o PC inteiro.</summary>
    public bool IsPartial => Checks.Any(c => c.State == CheckState.NotMeasured);

    /// <summary>Nada foi medido, então não há resposta.</summary>
    public bool IsEmpty => Checks.All(c => c.State == CheckState.NotMeasured);

    /// <summary>Motivos que estavam na resposta anterior e não estão mais, só do que foi medido de novo.</summary>
    public IReadOnlyList<SlownessReason> SolvedSince(SlownessReport? previous) => previous is null
        ? []
        : [.. previous.Reasons.Where(before =>
            Reasons.All(now => now.Kind != before.Kind)
            && Checks.Any(c => c.Area == before.Area && c.State != CheckState.NotMeasured)
            && KnowsAgain(before.Kind))];

    /// <summary>O disco é medido por mais de um caminho: o que ficou sem resposta não conta como resolvido.</summary>
    private bool KnowsAgain(SlownessKind kind) => kind switch
    {
        SlownessKind.DiskBusy or SlownessKind.DiskIsHard => Reading.Disk?.ActivePercent is not null,
        SlownessKind.DiskHot => Reading.Disk?.Hardware?.Reading?.TemperatureC is not null,
        SlownessKind.DiskFailing => Reading.Disk?.Hardware?.Verdict.State == PartState.Good,
        _ => true,
    };
}
