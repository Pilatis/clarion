namespace Limpador.Core.Memory;

/// <summary>Lê o uso atual de memória física.</summary>
public interface IMemoryInfo
{
    /// <summary>Retorna (total, disponível) em bytes.</summary>
    (ulong TotalBytes, ulong AvailableBytes) Read();
}
