using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Clarion.Core.Specs;
using Microsoft.Win32;

namespace Clarion.App.Services.Hardware;

/// <summary>Lê a configuração do PC. Muda pouco, então é lida uma vez e de novo só quando a pessoa pede.</summary>
internal static partial class SpecReader
{
    private const string VideoClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    public static PcSpecs Read()
    {
        string? maker = null, model = null;
        ulong? usable = null;
        var hypervisor = false;
        Wmi.Query("SELECT Manufacturer, Model, TotalPhysicalMemory, HypervisorPresent FROM Win32_ComputerSystem", item =>
        {
            maker = item.Text("Manufacturer");
            model = item.Text("Model");
            usable = (ulong?)item.Number("TotalPhysicalMemory");
            hypervisor = item["HypervisorPresent"] is true;
        });

        return new PcSpecs
        {
            Processor = Processor(hypervisor),
            Memory = Memory(usable),
            Board = Board(maker, model),
            Graphics = Graphics(),
            Monitors = Monitors(),
            Networks = Networks(),
            Sounds = Sounds(),
            Windows = Windows(),
        };
    }

    private static ProcessorSpec? Processor(bool hypervisor)
    {
        ProcessorSpec? spec = null;
        Wmi.Query("SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L2CacheSize, L3CacheSize, SocketDesignation, VirtualizationFirmwareEnabled FROM Win32_Processor", item =>
        {
            if (item.Text("Name") is not { } name)
            {
                return;
            }

            // Placa com dois processadores: os núcleos somam, o resto é igual.
            spec = new ProcessorSpec(name)
            {
                Maker = item.Text("Manufacturer"),
                Cores = Sum(spec?.Cores, item.Number("NumberOfCores")),
                Threads = Sum(spec?.Threads, item.Number("NumberOfLogicalProcessors")),
                BaseMegahertz = (int?)item.Number("MaxClockSpeed"),
                L2Kilobytes = item.Number("L2CacheSize"),
                L3Kilobytes = item.Number("L3CacheSize"),
                Socket = item.Text("SocketDesignation"),

                // Com o Hyper-V ligado o Windows responde "desligada", mas ela está em uso.
                Virtualization = hypervisor || item["VirtualizationFirmwareEnabled"] is true ? true : item["VirtualizationFirmwareEnabled"] as bool?,
            };
        });
        return spec;

        static int? Sum(int? before, long? now) => now is null ? before : (before ?? 0) + (int)now;
    }

    private static MemorySpec Memory(ulong? usable)
    {
        var modules = new List<MemoryModuleSpec>();
        Wmi.Query("SELECT DeviceLocator, Capacity, SMBIOSMemoryType, ConfiguredClockSpeed, Speed, Manufacturer, PartNumber, SerialNumber FROM Win32_PhysicalMemory", item =>
        {
            if (item.Number("Capacity") is > 0 and var bytes)
            {
                modules.Add(new MemoryModuleSpec(item.Text("DeviceLocator") ?? string.Empty, (ulong)bytes)
                {
                    TypeCode = (int?)item.Number("SMBIOSMemoryType"),
                    Speed = Positive(item.Number("ConfiguredClockSpeed")),
                    RatedSpeed = Positive(item.Number("Speed")),
                    Maker = item.Text("Manufacturer"),
                    PartNumber = item.Text("PartNumber"),
                    Serial = item.Text("SerialNumber"),
                });
            }
        });

        long slots = 0;
        Wmi.Query("SELECT MemoryDevices FROM Win32_PhysicalMemoryArray WHERE Use = 3", item => slots += item.Number("MemoryDevices") ?? 0);
        return new MemorySpec(modules) { UsableBytes = usable, Slots = Positive(slots) };
    }

    private static BoardSpec Board(string? computerMaker, string? computerModel)
    {
        var board = new BoardSpec { ComputerMaker = computerMaker, ComputerModel = computerModel };
        Wmi.Query("SELECT Manufacturer, Product, SerialNumber FROM Win32_BaseBoard", item => board = board with
        {
            Maker = item.Text("Manufacturer"),
            Product = item.Text("Product"),
            Serial = item.Text("SerialNumber"),
        });
        Wmi.Query("SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate, SerialNumber FROM Win32_BIOS", item => board = board with
        {
            BiosMaker = item.Text("Manufacturer"),
            BiosVersion = item.Text("SMBIOSBIOSVersion"),
            BiosDate = item.Date("ReleaseDate"),
            ComputerSerial = item.Text("SerialNumber"),
        });
        return board;
    }

    private static List<GraphicsSpec> Graphics()
    {
        var memory = VideoMemory();
        var real = new List<GraphicsSpec>();
        var emulated = new List<GraphicsSpec>();
        Wmi.Query("SELECT Name, AdapterRAM, DriverVersion, DriverDate, ConfigManagerErrorCode, PNPDeviceID FROM Win32_VideoController", item =>
        {
            if (item.Text("Name") is not { } name)
            {
                return;
            }

            (IsVirtual(item.Text("PNPDeviceID")) ? emulated : real).Add(new GraphicsSpec(name)
            {
                // AdapterRAM para em 4 GB; o valor completo só está no registro.
                MemoryBytes = memory.TryGetValue(name, out var bytes) ? bytes : item.Number("AdapterRAM") is > 0 and < 4_000_000_000 and var small ? (ulong)small : null,
                DriverVersion = item.Text("DriverVersion"),
                DriverDate = item.Date("DriverDate"),
                ProblemCode = (int)(item.Number("ConfigManagerErrorCode") ?? 0),
            });
        });
        return real.Count > 0 ? real : emulated;
    }

    private static Dictionary<string, ulong> VideoMemory()
    {
        var memory = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(VideoClass);
            foreach (var name in root?.GetSubKeyNames().Where(n => n.All(char.IsAsciiDigit)) ?? [])
            {
                using var key = root!.OpenSubKey(name);
                if (key?.GetValue("DriverDesc") is string gpu && key.GetValue("HardwareInformation.qwMemorySize") is long and > 0 and var bytes)
                {
                    memory[gpu] = (ulong)bytes;
                }
            }
        }
        catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // Sem o registro, vale o que o WMI disser.
        }

        return memory;
    }

    private static List<MonitorSpec> Monitors()
    {
        const string suffix = "_0";
        var modes = DisplayModes.Read();
        var sizes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        Wmi.Query("SELECT InstanceName, MaxHorizontalImageSize, MaxVerticalImageSize FROM WmiMonitorBasicDisplayParams", item =>
        {
            if (item.Text("InstanceName") is { } id && item.Number("MaxHorizontalImageSize") is > 0 and var width && item.Number("MaxVerticalImageSize") is > 0 and var height)
            {
                sizes[id] = Math.Sqrt((width * width) + (height * height)) / 2.54;
            }
        }, Wmi.Hardware);

        var monitors = new List<MonitorSpec>();
        Wmi.Query("SELECT InstanceName, UserFriendlyName, SerialNumberID, YearOfManufacture FROM WmiMonitorID WHERE Active = TRUE", item =>
        {
            var id = item.Text("InstanceName") ?? string.Empty;
            var path = id.EndsWith(suffix, StringComparison.Ordinal) ? id[..^suffix.Length] : id;
            var mode = modes.TryGetValue(path, out var found) ? found : ((int Width, int Height, int Hertz)?)null;
            monitors.Add(new MonitorSpec(Letters(item["UserFriendlyName"]) ?? "Monitor")
            {
                Width = mode?.Width,
                Height = mode?.Height,
                Hertz = mode?.Hertz,
                Inches = sizes.TryGetValue(id, out var inches) ? inches : null,
                Year = (int?)item.Number("YearOfManufacture"),
                Serial = Letters(item["SerialNumberID"]),
            });
        }, Wmi.Hardware);
        return monitors;

        // Os textos do monitor vêm como uma lista de números, uma letra por número.
        static string? Letters(object? value) => value is ushort[] codes ? SpecText.Clean(string.Concat(codes.TakeWhile(c => c != 0).Select(c => (char)c))) : null;
    }

    private static List<NetworkSpec> Networks()
    {
        var active = NetworkInterface.GetAllNetworkInterfaces().ToDictionary(n => n.Id, StringComparer.OrdinalIgnoreCase);
        var list = new List<NetworkSpec>();
        Wmi.Query("SELECT Name, GUID, MACAddress, ConfigManagerErrorCode, PNPDeviceID FROM Win32_NetworkAdapter WHERE PhysicalAdapter = TRUE", item =>
        {
            if (item.Text("Name") is not { } name || IsVirtual(item.Text("PNPDeviceID")))
            {
                return;
            }

            var live = item.Text("GUID") is { } id ? active.GetValueOrDefault(id) : null;
            var connected = live?.OperationalStatus == OperationalStatus.Up;
            list.Add(new NetworkSpec(name, live?.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 || name.Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase) || name.Contains("Wireless", StringComparison.OrdinalIgnoreCase))
            {
                IsConnected = connected,
                BitsPerSecond = connected ? live!.Speed : null,
                Mac = item.Text("MACAddress"),
                Addresses = connected ? Addresses(live!) : [],
                ProblemCode = (int)(item.Number("ConfigManagerErrorCode") ?? 0),
            });
        });
        return [.. list.OrderByDescending(n => n.IsConnected)];

        static IReadOnlyList<string> Addresses(NetworkInterface adapter)
        {
            try
            {
                return [.. adapter.GetIPProperties().UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork || !a.Address.IsIPv6LinkLocal).Select(a => a.Address.ToString())];
            }
            catch (NetworkInformationException)
            {
                return [];
            }
        }
    }

    private static List<SoundSpec> Sounds()
    {
        var list = new List<SoundSpec>();
        Wmi.Query("SELECT Name, ConfigManagerErrorCode, PNPDeviceID FROM Win32_SoundDevice", item =>
        {
            if (item.Text("Name") is { } name && !IsVirtual(item.Text("PNPDeviceID")))
            {
                list.Add(new SoundSpec(name, (int)(item.Number("ConfigManagerErrorCode") ?? 0)));
            }
        });
        return list;
    }

    private static WindowsSpec Windows()
    {
        var spec = new WindowsSpec
        {
            Architecture = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "ARM de 64 bits" : Environment.Is64BitOperatingSystem ? "64 bits" : "32 bits",
            ComputerName = Environment.MachineName,
            UserName = Environment.UserName,
        };
        Wmi.Query("SELECT Caption, InstallDate FROM Win32_OperatingSystem", item => spec = spec with
        {
            Edition = item.Text("Caption")?.Replace("Microsoft ", string.Empty, StringComparison.Ordinal),
            InstalledOn = item.Date("InstallDate"),
        });

        string? tpm = null;
        if (Wmi.Query("SELECT SpecVersion FROM Win32_Tpm", item => tpm = item.Text("SpecVersion")?.Split(',')[0].Trim(), @"root\cimv2\Security\MicrosoftTpm"))
        {
            tpm ??= string.Empty;
        }

        bool? uefi = GetFirmwareType(out var firmware) ? firmware switch { 1 => false, 2 => true, _ => null } : null;
        return spec with
        {
            Release = Read(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion") as string,
            Build = Read(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild") is string build
                ? Read(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR") is int revision ? $"{build}.{revision}" : build
                : null,
            Uefi = uefi,
            SecureBoot = Read(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") is int on ? on == 1 : uefi == false ? false : null,
            Tpm = tpm,
        };
    }

    private static object? Read(string path, string name)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            return key?.GetValue(name);
        }
        catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>Criada por programa (VPN, áudio e telas virtuais) ou ligada por Bluetooth: não é peça do PC.</summary>
    private static bool IsVirtual(string? device) => device is null
        || device.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase)
        || device.StartsWith(@"SWD\", StringComparison.OrdinalIgnoreCase)
        || device.StartsWith("BTH", StringComparison.OrdinalIgnoreCase);

    private static int? Positive(long? value) => value is > 0 and <= int.MaxValue ? (int)value : null;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFirmwareType(out int type);
}
