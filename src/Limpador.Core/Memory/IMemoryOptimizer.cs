namespace Limpador.Core.Memory;

/// <summary>Resultado de cada etapa da limpeza de memória.</summary>
public sealed record OptimizerResult(
    MemoryCleanTargets Attempted,
    MemoryCleanTargets Succeeded,
    int ProcessesTrimmed,
    int ProcessesSkipped);

/// <summary>Executa as operações de liberação de memória do Windows.</summary>
public interface IMemoryOptimizer
{
    /// <param name="targets">O que liberar.</param>
    /// <param name="excludedProcesses">Nomes de processos (sem ".exe") que nunca são tocados.</param>
    OptimizerResult Optimize(MemoryCleanTargets targets, IReadOnlyCollection<string> excludedProcesses);
}
