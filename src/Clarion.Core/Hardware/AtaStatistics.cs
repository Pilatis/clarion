using System.Buffers.Binary;

namespace Clarion.Core.Hardware;

/// <summary>
/// Lê as páginas do registro "Device Statistics" (04h) de um disco SATA. É a parte padronizada, em
/// que cada número diz se é suportado e se é válido, então não depende do fabricante.
/// </summary>
public static class AtaStatistics
{
    public const int PageLength = 512;
    public const byte LogAddress = 0x04;

    public const byte GeneralPage = 1;
    public const byte RotatingPage = 3;
    public const byte ErrorsPage = 4;
    public const byte TemperaturePage = 5;
    public const byte SolidStatePage = 7;

    private const int BlockSize = 512;

    /// <summary>As páginas que interessam para um tipo de disco.</summary>
    public static IReadOnlyList<byte> PagesFor(DiskKind kind) => kind == DiskKind.Hdd
        ? [GeneralPage, RotatingPage, ErrorsPage, TemperaturePage]
        : [GeneralPage, ErrorsPage, TemperaturePage, SolidStatePage];

    /// <summary>Junta uma página à leitura. Página de outro número ou de outro registro é ignorada.</summary>
    public static DiskReading Add(DiskReading reading, byte page, ReadOnlySpan<byte> data)
    {
        ArgumentNullException.ThrowIfNull(reading);
        if (data.Length < PageLength || BinaryPrimitives.ReadUInt16LittleEndian(data) != 1 || data[2] != page)
        {
            return reading;
        }

        var added = page switch
        {
            GeneralPage => new DiskReading
            {
                PowerCycles = (long?)Value(data, 8, 4),
                PowerOnHours = (long?)Value(data, 16, 4),
                WrittenBytes = Value(data, 24, 6) * BlockSize,
            },
            RotatingPage => new DiskReading { ReallocatedSectors = (long?)Value(data, 32, 4) },
            ErrorsPage => new DiskReading { MediaErrors = (long?)Value(data, 8, 4) },
            TemperaturePage => new DiskReading
            {
                TemperatureC = Value(data, 8, 1) is { } now ? Temperature.Plausible((sbyte)now) : null,
                HotAtC = Value(data, 88, 1) is { } limit ? Temperature.Plausible((sbyte)limit) : null,
            },
            SolidStatePage => new DiskReading { UsedPercent = (int?)Value(data, 8, 1) },
            _ => new DiskReading(),
        };
        return added.HasData || added.WrittenBytes is not null ? reading.Or(added with { Source = DiskSource.AtaStatistics }) : reading;
    }

    /// <summary>Os 7 primeiros bytes são o número; o último diz se ele é suportado (bit 7) e válido (bit 6).</summary>
    private static ulong? Value(ReadOnlySpan<byte> data, int offset, int bytes)
    {
        const byte supportedAndValid = 0xC0;
        var entry = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        return (entry >> 56 & supportedAndValid) == supportedAndValid ? entry & ((1UL << (bytes * 8)) - 1) : null;
    }
}
