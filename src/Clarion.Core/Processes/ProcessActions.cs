namespace Clarion.Core.Processes;

/// <summary>Prioridade de um programa, do jeito que o Gerenciador de Tarefas mostra.</summary>
public enum ProgramPriority
{
    Low,
    BelowNormal,
    Normal,
    AboveNormal,
    High,
}

/// <summary>Resultado de uma ação: quantos processos foram afetados e quantos o Windows recusou.</summary>
public readonly record struct ProcessActionResult(int Affected, int Failed)
{
    public static ProcessActionResult Refused => new(0, 0);
}

/// <summary>Ações sobre todos os processos de um programa (pelo nome, sem ".exe").</summary>
public interface IProcessActions
{
    /// <summary>Finaliza o programa. Processos essenciais do Windows e o próprio Clarion são recusados.</summary>
    ProcessActionResult EndProgram(string processName);

    /// <summary>Pede ao Windows que devolva a memória que o programa não está usando agora.</summary>
    ProcessActionResult TrimMemory(string processName);

    ProcessActionResult SetPriority(string processName, ProgramPriority priority);

    /// <summary>Todos os processos do programa já cedem a vez para os outros.</summary>
    bool HasLowPriority(string processName);

    /// <summary>Indica se o programa pode ser finalizado por aqui.</summary>
    bool CanEnd(string processName);
}
