using Clarion.Core.Hardware;
using Clarion.Core.Security;

namespace Clarion.Core.Health;

/// <summary>Estado geral do PC, calculado a partir de disco, memória e lixo encontrado.</summary>
public enum HealthLevel
{
    Good,
    Fair,
    Poor,
}

/// <summary>O que mais pesa no índice agora.</summary>
public enum HealthIssue
{
    None,
    DiskAlmostFull,
    MemoryHigh,
    JunkFound,
    ThreatFound,
    AntivirusOff,
    AntivirusOutdated,

    /// <summary>Um disco avisa que vai falhar: os arquivos da pessoa estão em risco.</summary>
    DiskFailing,

    /// <summary>Um disco com erros, no fim da vida ou quente demais.</summary>
    DiskWorn,
}

/// <summary>Os números usados no cálculo. <see cref="ReclaimableBytes"/> é nulo antes da primeira análise.</summary>
public readonly record struct HealthInput(
    double DiskUsedFraction,
    double MemoryUsedPercent,
    long? ReclaimableBytes,
    ProtectionState Protection = ProtectionState.Unknown,
    PartState Disks = PartState.Unknown);

public readonly record struct HealthReport(int Score, HealthLevel Level, HealthIssue MainIssue);

/// <summary>
/// Índice de saúde de 0 a 100. Começa em 100 e perde pontos por disco cheio (até 40),
/// memória alta (até 25) e lixo que pode ser liberado (até 20). É uma régua simples e
/// previsível, não um diagnóstico: serve para dizer onde vale a pena agir primeiro.
/// Segurança e disco com defeito entram como teto: com ameaça ativa, sem antivírus ou com um disco
/// prestes a falhar, nada mais compensa.
/// </summary>
public static class HealthScore
{
    public const double DiskComfortFraction = 0.75;
    public const double MemoryComfortPercent = 60;
    public const int MaxDiskPenalty = 40;
    public const int MaxMemoryPenalty = 25;
    public const int MaxJunkPenalty = 20;
    public const int OutdatedPenalty = 10;
    public const int WornDiskPenalty = 10;
    public const int FailingDiskCeiling = 35;
    public const int ThreatCeiling = 40;
    public const int AntivirusOffCeiling = 59;
    private const double JunkPenaltyPerGigabyte = 3;
    private const double Gigabyte = 1024d * 1024 * 1024;

    public static HealthReport Evaluate(HealthInput input)
    {
        var disk = Ramp(input.DiskUsedFraction, DiskComfortFraction, 1.0) * MaxDiskPenalty;
        var memory = Ramp(input.MemoryUsedPercent, MemoryComfortPercent, 100) * MaxMemoryPenalty;
        var junk = Math.Min(MaxJunkPenalty, Math.Max(0, input.ReclaimableBytes ?? 0) / Gigabyte * JunkPenaltyPerGigabyte);

        var outdated = input.Protection == ProtectionState.Outdated ? OutdatedPenalty : 0;
        var worn = input.Disks == PartState.Attention ? WornDiskPenalty : 0;

        var ceiling = input.Protection switch
        {
            ProtectionState.ThreatFound => ThreatCeiling,
            ProtectionState.AntivirusOff => AntivirusOffCeiling,
            _ => 100,
        };
        ceiling = input.Disks == PartState.Critical ? Math.Min(ceiling, FailingDiskCeiling) : ceiling;
        var score = (int)Math.Round(Math.Clamp(100 - disk - memory - junk - outdated - worn, 0, ceiling));
        var level = score switch
        {
            >= 80 => HealthLevel.Good,
            >= 60 => HealthLevel.Fair,
            _ => HealthLevel.Poor,
        };

        var issue = HealthIssue.None;
        var worst = 2.0; // penalidades pequenas não viram "o problema principal"
        if (disk > worst)
        {
            (issue, worst) = (HealthIssue.DiskAlmostFull, disk);
        }

        if (memory > worst)
        {
            (issue, worst) = (HealthIssue.MemoryHigh, memory);
        }

        if (junk > worst)
        {
            (issue, worst) = (HealthIssue.JunkFound, junk);
        }

        if (outdated > worst)
        {
            (issue, worst) = (HealthIssue.AntivirusOutdated, outdated);
        }

        if (worn > worst)
        {
            issue = HealthIssue.DiskWorn;
        }

        // Arquivo perdido não volta: o disco que vai falhar vem antes de tudo.
        issue = (input.Disks, input.Protection) switch
        {
            (PartState.Critical, _) => HealthIssue.DiskFailing,
            (_, ProtectionState.ThreatFound) => HealthIssue.ThreatFound,
            (_, ProtectionState.AntivirusOff) => HealthIssue.AntivirusOff,
            _ => issue,
        };

        return new HealthReport(score, level, issue);
    }

    /// <summary>0 até <paramref name="start"/>, sobe em linha reta até 1 em <paramref name="end"/>.</summary>
    private static double Ramp(double value, double start, double end)
    {
        if (double.IsNaN(value))
        {
            return 0;
        }

        return Math.Clamp((value - start) / (end - start), 0, 1);
    }
}
