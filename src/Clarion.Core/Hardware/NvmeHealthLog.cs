using System.Buffers.Binary;

namespace Clarion.Core.Hardware;

/// <summary>
/// Lê o registro de saúde de um SSD NVMe (Log Page 02h, "SMART / Health Information"). O formato é
/// do padrão NVMe, igual para todos os fabricantes.
/// </summary>
public static class NvmeHealthLog
{
    public const int Length = 512;

    /// <summary>Cada unidade de dados do NVMe são mil blocos de 512 bytes.</summary>
    private const ulong DataUnit = 512_000;

    /// <summary>Nulo quando o registro veio curto ou vazio (o disco não respondeu de verdade).</summary>
    public static DiskReading? Parse(ReadOnlySpan<byte> log)
    {
        if (log.Length < Length || log[..Length].IndexOfAnyExcept((byte)0) < 0 || log[..Length].IndexOfAnyExcept((byte)0xFF) < 0)
        {
            return null;
        }

        return new DiskReading
        {
            Source = DiskSource.NvmeLog,
            Warnings = (NvmeWarnings)(log[0] & 0x1F),
            TemperatureC = Temperature.FromKelvin(BinaryPrimitives.ReadUInt16LittleEndian(log[1..])),
            UsedPercent = log[5],
            WrittenBytes = Counter(log[48..]) is { } units && units <= ulong.MaxValue / DataUnit ? units * DataUnit : null,
            PowerCycles = Signed(Counter(log[112..])),
            PowerOnHours = Signed(Counter(log[128..])),
            UnsafeShutdowns = Signed(Counter(log[144..])),
            MediaErrors = Signed(Counter(log[160..])),
        };
    }

    /// <summary>Os contadores têm 128 bits. Nenhum disco de verdade passa de 64; passou, é lixo.</summary>
    private static ulong? Counter(ReadOnlySpan<byte> field) =>
        BinaryPrimitives.ReadUInt64LittleEndian(field[8..]) == 0 ? BinaryPrimitives.ReadUInt64LittleEndian(field) : null;

    private static long? Signed(ulong? value) => value is { } v && v <= long.MaxValue ? (long)v : null;
}
