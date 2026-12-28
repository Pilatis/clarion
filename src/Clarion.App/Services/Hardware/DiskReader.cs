using System.Management;
using Clarion.Core.Hardware;

namespace Clarion.App.Services.Hardware;

/// <summary>Encontra os discos do PC e lê a saúde de cada um pelo melhor caminho que ele aceita.</summary>
internal static class DiskReader
{
    /// <summary>Discos de verdade, sem os virtuais, os montados de arquivo e os espaços de armazenamento.</summary>
    public static IReadOnlyList<DiskIdentity>? List()
    {
        var letters = new Dictionary<int, SortedSet<string>>();
        Wmi.Query("SELECT DiskNumber, DriveLetter FROM MSFT_Partition", item =>
        {
            if (item.Number("DiskNumber") is { } number && item["DriveLetter"] is char letter && char.IsAsciiLetter(letter))
            {
                (letters.TryGetValue((int)number, out var set) ? set : letters[(int)number] = []).Add($"{char.ToUpperInvariant(letter)}:");
            }
        }, Wmi.Storage);

        var disks = new List<DiskIdentity>();
        var answered = Wmi.Query("SELECT DeviceId, FriendlyName, MediaType, BusType, Size, HealthStatus, SerialNumber, FirmwareVersion FROM MSFT_PhysicalDisk", item =>
        {
            var bus = item.Number("BusType");
            if (item.Number("DeviceId") is not { } id || item.Number("Size") is not { } size || size <= 0 || bus is 14 or 15 or 16)
            {
                return;
            }

            var number = (int)id;
            disks.Add(new DiskIdentity(
                number,
                item.Text("FriendlyName") ?? "Disco",
                KindOf(item.Number("MediaType"), bus, number),
                bus switch
                {
                    3 or 11 => DiskBus.Sata,
                    7 => DiskBus.Usb,
                    17 => DiskBus.Nvme,
                    _ => DiskBus.Other,
                },
                (ulong)size,
                letters.TryGetValue(number, out var own) ? [.. own] : [],
                item.Number("HealthStatus") switch
                {
                    0 => WindowsDiskHealth.Healthy,
                    1 => WindowsDiskHealth.Warning,
                    2 => WindowsDiskHealth.Unhealthy,
                    _ => WindowsDiskHealth.Unknown,
                },
                item.Text("SerialNumber"),
                item.Text("FirmwareVersion")));
        }, Wmi.Storage);

        return answered ? [.. disks.OrderBy(d => d.IsExternal).ThenBy(d => d.Number)] : null;
    }

    /// <summary>Lê um disco. HD parado não é acordado: vale a última leitura que se tem dele.</summary>
    public static DiskStatus Read(DiskIdentity disk, DiskReading? last)
    {
        using var native = NativeDisk.Open(disk.Number);
        if (native is not null && disk.Kind != DiskKind.Ssd && native.IsAsleep)
        {
            return DiskStatus.From(disk, last, asleep: true);
        }

        var reading = native is null || disk.IsExternal ? new DiskReading() : ReadNative(native, disk);
        if (!reading.HasData)
        {
            reading = reading.Or(ReadWindows(disk.Number));
        }

        return DiskStatus.From(disk, reading.HasData || reading.PredictsFailure ? reading : null);
    }

    private static DiskReading ReadNative(NativeDisk native, DiskIdentity disk)
    {
        // Um SSD NVMe atrás do RAID da Intel aparece como "outro": por isso a pergunta NVMe vem primeiro.
        if (disk.Bus != DiskBus.Sata && native.ReadNvme() is { } nvme)
        {
            return nvme.Or(native.ReadTemperature());
        }

        if (disk.Bus == DiskBus.Nvme)
        {
            return native.ReadTemperature();
        }

        // Primeiro o que é padronizado; a tabela do fabricante só completa o que faltar.
        return native.ReadAtaStatistics(disk.Kind)
            .Or(native.ReadSmart(disk.Name, disk.Firmware, disk.Kind))
            .Or(native.ReadTemperature());
    }

    /// <summary>
    /// O que o Windows guarda sobre o disco, para quando ele não responde direto. O desgaste fica de
    /// fora: aqui vem 0 tanto para "novo" quanto para "não sei".
    /// </summary>
    private static DiskReading? ReadWindows(int number)
    {
        DiskReading? reading = null;
        Wmi.Query($"SELECT * FROM MSFT_PhysicalDisk WHERE DeviceId = '{number}'", item =>
        {
            using var related = ((ManagementObject)item).GetRelated("MSFT_StorageReliabilityCounter");
            foreach (var counter in related)
            {
                using (counter)
                {
                    reading = new DiskReading
                    {
                        Source = DiskSource.Windows,
                        TemperatureC = counter.Number("Temperature") is { } heat and < 200 ? Temperature.Plausible((int)heat) : null,
                        PowerOnHours = counter.Number("PowerOnHours") is > 0 and var hours ? hours : null,
                        MediaErrors = counter.Number("ReadErrorsUncorrected"),
                    };
                }
            }
        }, Wmi.Storage);
        return reading;
    }

    private static DiskKind KindOf(long? media, long? bus, int number)
    {
        if (media is 3 or 4 || bus == 17)
        {
            return media == 3 ? DiskKind.Hdd : DiskKind.Ssd;
        }

        if (bus == 7)
        {
            return DiskKind.Unknown; // o adaptador USB costuma responder qualquer coisa
        }

        using var native = NativeDisk.Open(number);
        return native?.Spins switch
        {
            true => DiskKind.Hdd,
            false => DiskKind.Ssd,
            null => DiskKind.Unknown,
        };
    }
}
