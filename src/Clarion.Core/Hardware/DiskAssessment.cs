namespace Clarion.Core.Hardware;

/// <summary>Um problema do disco. A ordem é a de importância: o primeiro é o que a tela explica.</summary>
public enum DiskIssue
{
    /// <summary>O disco avisa que vai falhar.</summary>
    PredictsFailure,

    /// <summary>O SSD parou de aceitar gravações para proteger os dados.</summary>
    ReadOnly,

    /// <summary>O SSD perdeu confiabilidade por erros internos.</summary>
    Unreliable,

    /// <summary>As reservas do SSD acabaram.</summary>
    SpareLow,

    /// <summary>O Windows marcou o disco como com defeito.</summary>
    WindowsUnhealthy,

    /// <summary>HD com setores que falham.</summary>
    BadSectors,

    /// <summary>Dados que não puderam ser lidos.</summary>
    MediaErrors,

    /// <summary>HD que já trocou setores por reservas.</summary>
    Reallocated,

    /// <summary>O Windows pôs o disco em alerta.</summary>
    WindowsWarning,

    /// <summary>SSD perto do fim do desgaste previsto.</summary>
    Worn,

    /// <summary>Quente demais agora.</summary>
    Hot,
}

/// <summary>A conclusão sobre um disco.</summary>
public sealed record DiskVerdict(PartState State, IReadOnlyList<DiskIssue> Issues)
{
    public DiskIssue? Main => Issues.Count > 0 ? Issues[0] : null;
}

/// <summary>
/// Decide como o disco está. Crítico só quando o próprio disco ou o Windows diz que ele vai falhar:
/// a pessoa precisa poder confiar no vermelho.
/// </summary>
public static class DiskAssessment
{
    /// <summary>Com 10% de vida ou menos, já vale planejar a troca.</summary>
    public const int WornAtUsedPercent = 90;

    private const int HddHot = 55;
    private const int SataHot = 65;
    private const int NvmeHot = 75;

    public static DiskVerdict Evaluate(DiskIdentity disk, DiskReading? reading)
    {
        ArgumentNullException.ThrowIfNull(disk);
        var issues = new List<DiskIssue>();
        var r = reading ?? new DiskReading();
        var warnings = r.Warnings;

        Add(DiskIssue.PredictsFailure, r.PredictsFailure);
        Add(DiskIssue.ReadOnly, warnings.HasFlag(NvmeWarnings.ReadOnly));
        Add(DiskIssue.Unreliable, warnings.HasFlag(NvmeWarnings.ReliabilityDegraded));
        Add(DiskIssue.SpareLow, warnings.HasFlag(NvmeWarnings.SpareLow));
        Add(DiskIssue.WindowsUnhealthy, disk.Windows == WindowsDiskHealth.Unhealthy);
        var critical = issues.Count > 0;

        Add(DiskIssue.BadSectors, r.PendingSectors > 0);
        Add(DiskIssue.MediaErrors, r.MediaErrors > 0);
        Add(DiskIssue.Reallocated, r.ReallocatedSectors > 0);
        Add(DiskIssue.WindowsWarning, disk.Windows == WindowsDiskHealth.Warning);
        Add(DiskIssue.Worn, r.UsedPercent >= WornAtUsedPercent);
        Add(DiskIssue.Hot, r.TemperatureC >= HotAt(disk, reading) || warnings.HasFlag(NvmeWarnings.Temperature));

        var state = critical ? PartState.Critical
            : issues.Count > 0 ? PartState.Attention
            : r.HasData || disk.Windows == WindowsDiskHealth.Healthy ? PartState.Good
            : PartState.Unknown;
        return new DiskVerdict(state, issues);

        void Add(DiskIssue issue, bool present)
        {
            if (present)
            {
                issues.Add(issue);
            }
        }
    }

    /// <summary>A partir de quanto o disco está quente: o limite que ele mesmo informa ou, sem isso, o comum do tipo.</summary>
    public static int HotAt(DiskIdentity disk, DiskReading? reading)
    {
        ArgumentNullException.ThrowIfNull(disk);
        return reading?.HotAtC is { } own and >= 45 and <= 110 ? own
            : disk.Kind == DiskKind.Hdd ? HddHot
            : disk.Bus == DiskBus.Nvme ? NvmeHot
            : SataHot;
    }
}
