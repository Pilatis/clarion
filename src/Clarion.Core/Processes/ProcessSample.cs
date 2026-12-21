namespace Clarion.Core.Processes;

/// <summary>
/// Um processo num instante: memória em uso e tempo de CPU acumulado. <c>Path</c> é o
/// caminho do executável, quando o Windows deixa ler (nulo para processos protegidos).
/// <c>TotalProcessorTime</c> é nulo quando o Windows não deixa ler o tempo de CPU.
/// </summary>
public sealed record ProcessSample(int Id, string Name, long WorkingSetBytes, TimeSpan? TotalProcessorTime, string? Path);

/// <summary>Lê a lista de processos abertos.</summary>
public interface IProcessSource
{
    IReadOnlyList<ProcessSample> Capture();
}
