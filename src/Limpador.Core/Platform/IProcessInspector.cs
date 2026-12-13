namespace Limpador.Core.Platform;

/// <summary>Consulta processos em execução.</summary>
public interface IProcessInspector
{
    /// <summary>Indica se algum processo com esse nome (sem ".exe") está aberto.</summary>
    bool IsRunning(string processName);
}
