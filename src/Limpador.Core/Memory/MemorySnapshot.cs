namespace Limpador.Core.Memory;

/// <summary>Uma leitura do uso de memória física.</summary>
public readonly record struct MemorySnapshot(DateTimeOffset Timestamp, ulong TotalBytes, ulong AvailableBytes)
{
    public ulong UsedBytes => TotalBytes - AvailableBytes;

    /// <summary>Uso em porcentagem, de 0 a 100.</summary>
    public double UsedPercent => TotalBytes == 0 ? 0 : UsedBytes * 100.0 / TotalBytes;
}
