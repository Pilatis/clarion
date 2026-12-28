using System.Buffers.Binary;
using Clarion.Core.Hardware;

namespace Clarion.Core.Tests.Hardware;

/// <summary>Discos e registros de exemplo para os testes da Saúde do PC.</summary>
internal static class Samples
{
    public static readonly DateTimeOffset Now = new(2026, 12, 28, 9, 30, 0, TimeSpan.FromHours(-3));

    public static DiskIdentity Disk(DiskKind kind = DiskKind.Ssd, DiskBus bus = DiskBus.Sata, int number = 0, ulong size = 240_057_409_536, string name = "KINGSTON SA400S37240G", string[]? letters = null, WindowsDiskHealth windows = WindowsDiskHealth.Healthy) =>
        new(number, name, kind, bus, size, letters ?? ["C:"], windows, "SERIE123", "SBFK61K1");

    public static HardwareSnapshot Snapshot(params DiskStatus[] disks) => new(Now, disks, [], null, new SystemSignals([]));

    public static HardwareSnapshot Snapshot(DateTimeOffset when, DiskReading reading, DiskIdentity? disk = null) =>
        new(when, [DiskStatus.From(disk ?? Disk(), reading)], [], null, new SystemSignals([]));

    public static byte[] Nvme(int kelvin = 312, byte used = 6, ulong units = 26_000_000, ulong hours = 7412, ulong errors = 0, byte warning = 0)
    {
        var log = new byte[NvmeHealthLog.Length];
        log[0] = warning;
        BinaryPrimitives.WriteUInt16LittleEndian(log.AsSpan(1), (ushort)kelvin);
        log[3] = 100;
        log[5] = used;
        BinaryPrimitives.WriteUInt64LittleEndian(log.AsSpan(48), units);
        BinaryPrimitives.WriteUInt64LittleEndian(log.AsSpan(112), 1200);
        BinaryPrimitives.WriteUInt64LittleEndian(log.AsSpan(128), hours);
        BinaryPrimitives.WriteUInt64LittleEndian(log.AsSpan(144), 33);
        BinaryPrimitives.WriteUInt64LittleEndian(log.AsSpan(160), errors);
        return log;
    }

    public static byte[] Smart(params (byte Id, byte Current, ulong Raw)[] attributes)
    {
        var table = new byte[SmartTable.Length];
        table[0] = 16;
        for (var i = 0; i < attributes.Length; i++)
        {
            var entry = table.AsSpan(2 + (i * 12), 12);
            entry[0] = attributes[i].Id;
            entry[3] = attributes[i].Current;
            entry[4] = attributes[i].Current;
            BinaryPrimitives.WriteUInt32LittleEndian(entry[5..], (uint)attributes[i].Raw);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[9..], (ushort)(attributes[i].Raw >> 32));
        }

        return table;
    }

    public static byte[] AtaPage(byte page, params (int Offset, ulong Value, bool Valid)[] values)
    {
        var data = new byte[AtaStatistics.PageLength];
        BinaryPrimitives.WriteUInt16LittleEndian(data, 1);
        data[2] = page;
        foreach (var (offset, value, valid) in values)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(offset), value | (valid ? 0xC0UL : 0x80UL) << 56);
        }

        return data;
    }
}
