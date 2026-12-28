using Clarion.Core.Hardware;

namespace Clarion.Core.Slowness;

/// <summary>
/// Transforma as medições em motivos. Cada regra olha uma parte do PC e só aponta algo quando o
/// número medido passa do limite; sem medição, não há motivo.
/// </summary>
public static class SlownessDiagnosis
{
    public const double ProcessorHigh = 60;
    public const double ProcessorFull = 85;

    /// <summary>Um programa sozinho acima disto pesa, mesmo com folga no total.</summary>
    public const double ProgramHeavy = 30;

    public const double MemoryHigh = 80;
    public const double MemoryFull = 90;

    /// <summary>Com a memória alta, buscas no disco acima disto já se sentem ao trocar de programa.</summary>
    public const double PagingHeavy = 500;

    public const double DiskBusy = 50;
    public const double DiskSaturated = 80;

    /// <summary>Um SSD responde em menos de 1 ms e um HD, em uns 10. Acima disto, há fila.</summary>
    public const double DiskSlowMs = 25;

    /// <summary>Um HD com fila: acima do tempo normal de um pedido só.</summary>
    public const double HardDiskSlowMs = 15;

    public const double DiskSpaceLow = 0.10;
    public const double DiskSpaceCritical = 0.05;

    /// <summary>Com isto livre o Windows trabalha bem, por maior que seja o disco.</summary>
    public const long DiskSpaceEnough = 50L * 1024 * 1024 * 1024;

    public static readonly TimeSpan BootSlow = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan BootVerySlow = TimeSpan.FromSeconds(120);

    /// <summary>Parte da memória tomada por quem abriu com o Windows.</summary>
    public const double StartupMemory = 0.15;

    /// <summary>Com menos programas que isto, desligar algum quase não muda.</summary>
    public const int StartupPrograms = 4;

    public const double PingHigh = 130;

    private const double WorkingHard = 50;
    private const double SpeedLow = 60;
    private const double SpeedVeryLow = 40;
    private const double CulpritShare = 0.4;
    private const double WorthListing = 3;
    private const int ListedPrograms = 3;

    public static SlownessReport From(SlownessReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        List<SlownessReason> reasons =
        [
            .. Processor(reading),
            .. Memory(reading),
            .. Disk(reading),
            .. Startup(reading),
            .. Internet(reading),
        ];
        reasons = [.. reasons.OrderByDescending(r => r.IsStrong).ThenByDescending(r => r.Weight)];
        return new SlownessReport(reading, reasons, [.. Enum.GetValues<SlownessArea>().Select(area => Check(area, reading, reasons))]);
    }

    private static IEnumerable<SlownessReason> Processor(SlownessReading reading)
    {
        if (reading.Processor is not { } processor)
        {
            yield break;
        }

        var used = processor.UsedPercent;
        var heaviest = reading.Programs.Where(p => p.CpuPercent >= WorthListing).OrderByDescending(p => p.CpuPercent).Take(ListedPrograms).ToList();
        var first = heaviest.FirstOrDefault();
        var culprit = first is not null && (first.CpuPercent >= ProgramHeavy || first.CpuPercent >= used * CulpritShare) ? first : null;
        if (used >= ProcessorHigh || first?.CpuPercent >= ProgramHeavy)
        {
            var (fix, other) = FixFor(culprit, reading.Game);
            yield return new SlownessReason(SlownessKind.ProcessorBusy, SlownessArea.Processor, used >= ProcessorFull && culprit is not { IsLowPriority: true }, used, fix, other)
            {
                Culprit = culprit,
                Programs = heaviest,
            };
        }

        // Parado, o processador baixa a velocidade para economizar: só conta quando há trabalho.
        var held = used >= WorkingHard && processor.SpeedPercent <= SpeedLow;
        if (processor.Power != PowerLimit.None)
        {
            var fix = processor.Power == PowerLimit.SaverPlan ? SlownessFix.BalancedPower : SlownessFix.None;
            yield return new SlownessReason(SlownessKind.PowerSaving, SlownessArea.Processor, held, held ? 85 : 50, fix);
        }
        else if (held)
        {
            yield return new SlownessReason(SlownessKind.ProcessorHeld, SlownessArea.Processor, processor.SpeedPercent <= SpeedVeryLow, 75);
        }
    }

    private static IEnumerable<SlownessReason> Memory(SlownessReading reading)
    {
        if (reading.Memory is not { UsedPercent: >= MemoryHigh } memory)
        {
            yield break;
        }

        var strong = memory.UsedPercent >= MemoryFull || memory.PagesPerSecond >= PagingHeavy;
        yield return new SlownessReason(SlownessKind.MemoryFull, SlownessArea.Memory, strong, memory.UsedPercent, SlownessFix.FreeMemory, SlownessFix.SeeProcesses)
        {
            Programs = [.. reading.Programs.Where(p => p.CanEnd).OrderByDescending(p => p.MemoryBytes).Take(ListedPrograms)],
        };
    }

    private static IEnumerable<SlownessReason> Disk(SlownessReading reading)
    {
        if (reading.Disk is not { } disk)
        {
            yield break;
        }

        if (disk.ActivePercent is { } active)
        {
            // SSDs rápidos marcam 100% e ainda respondem na hora: sem demora, não é o que trava.
            var slow = disk.ResponseMs is null or >= DiskSlowMs;
            if (active >= DiskSaturated || (active >= DiskBusy && slow))
            {
                var culprit = disk.TopUser is { Share: >= CulpritShare } top ? top.Program : null;
                var (fix, other) = FixFor(culprit, reading.Game);
                yield return new SlownessReason(
                    SlownessKind.DiskBusy, SlownessArea.Disk, active >= DiskSaturated && slow, active, fix == SlownessFix.LowerPriority ? other : fix)
                {
                    Culprit = culprit,
                };
            }
        }

        foreach (var reason in DiskPart(disk))
        {
            yield return reason;
        }

        if (disk.TotalBytes > 0 && disk.FreeFraction < DiskSpaceLow && disk.FreeBytes < DiskSpaceEnough)
        {
            var critical = disk.FreeFraction < DiskSpaceCritical;
            yield return new SlownessReason(SlownessKind.DiskFull, SlownessArea.Disk, critical, critical ? 88 : 60, SlownessFix.CleanDisk, SlownessFix.FindLargeFiles);
        }
    }

    /// <summary>O que a própria peça explica: defeito, calor ou ser um HD.</summary>
    private static IEnumerable<SlownessReason> DiskPart(DriveReading disk)
    {
        if (disk.Hardware is not { } part)
        {
            yield break;
        }

        if (part.Verdict.State == PartState.Critical)
        {
            yield return new SlownessReason(SlownessKind.DiskFailing, SlownessArea.Disk, IsStrong: true, 100, SlownessFix.SeeHardware);
        }

        if (part.Verdict.Issues.Contains(DiskIssue.Hot))
        {
            yield return new SlownessReason(SlownessKind.DiskHot, SlownessArea.Disk, IsStrong: false, 62, SlownessFix.SeeHardware);
        }

        // Um HD com folga não trava nada: só entra quando ele mesmo está demorando.
        if (part.Disk.Kind == DiskKind.Hdd && disk is { ActivePercent: >= DiskBusy, ResponseMs: >= HardDiskSlowMs })
        {
            yield return new SlownessReason(SlownessKind.DiskIsHard, SlownessArea.Disk, IsStrong: false, 58);
        }
    }

    private static IEnumerable<SlownessReason> Startup(SlownessReading reading)
    {
        if (reading.Startup is not { Enabled: >= StartupPrograms } startup)
        {
            yield break;
        }

        var heavy = reading.Memory is { TotalBytes: > 0 } memory && startup.MemoryBytes >= memory.TotalBytes * StartupMemory;
        if (heavy || startup.BootTime >= BootSlow)
        {
            yield return new SlownessReason(
                SlownessKind.StartupHeavy, SlownessArea.Startup, startup.BootTime >= BootVerySlow, startup.BootTime >= BootVerySlow ? 65 : 45, SlownessFix.ChooseStartup);
        }
    }

    private static IEnumerable<SlownessReason> Internet(SlownessReading reading)
    {
        if (reading.Internet is not { } internet)
        {
            yield break;
        }

        if (internet.IsDown)
        {
            yield return new SlownessReason(SlownessKind.InternetDown, SlownessArea.Internet, IsStrong: true, 70, SlownessFix.RepairConnection);
        }
        else if (internet.Unstable || internet.PingMs >= PingHigh)
        {
            yield return new SlownessReason(SlownessKind.InternetUnstable, SlownessArea.Internet, IsStrong: false, 40, SlownessFix.TestConnection);
        }
    }

    /// <summary>
    /// O que oferecer contra um programa. Primeiro o que não faz perder nada. No que é do Windows não
    /// se mexe, e um jogo usa muito porque precisa.
    /// </summary>
    private static (SlownessFix Fix, SlownessFix Other) FixFor(ProgramLoad? culprit, string? game) => culprit switch
    {
        null => (SlownessFix.SeeProcesses, SlownessFix.None),
        _ when !culprit.CanEnd || WindowsWork.Describe(culprit.Name) is not null => (SlownessFix.None, SlownessFix.None),
        _ when string.Equals(culprit.Name, game, StringComparison.OrdinalIgnoreCase) => (SlownessFix.SeeProcesses, SlownessFix.None),
        { IsLowPriority: true } => (SlownessFix.EndProgram, SlownessFix.None),
        _ => (SlownessFix.LowerPriority, SlownessFix.EndProgram),
    };

    private static SlownessCheck Check(SlownessArea area, SlownessReading reading, List<SlownessReason> reasons)
    {
        var measured = area switch
        {
            SlownessArea.Processor => reading.Processor is not null,
            SlownessArea.Memory => reading.Memory is not null,
            SlownessArea.Disk => reading.Disk is not null,
            SlownessArea.Startup => reading.Startup is not null,
            _ => reading.Internet is not null,
        };
        var state = !measured ? CheckState.NotMeasured
            : reasons.Any(r => r.Area == area && r.IsStrong) ? CheckState.Problem
            : reasons.Any(r => r.Area == area) ? CheckState.Attention
            : CheckState.Good;
        return new SlownessCheck(area, state);
    }
}
