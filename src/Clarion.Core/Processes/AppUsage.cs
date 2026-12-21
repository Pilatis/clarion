namespace Clarion.Core.Processes;

/// <summary>
/// Uso de um programa, somando todos os processos com o mesmo nome
/// (o Chrome, por exemplo, abre dezenas).
/// </summary>
public sealed record AppUsage(string Name, string? Path, int ProcessCount, long WorkingSetBytes, double CpuPercent, bool CpuKnown = true);
