using System.Management;
using Clarion.Core.Drivers;

namespace Clarion.App.Services;

/// <summary>Lê drivers, dispositivos com problema e o modelo do PC pelo WMI (o mesmo que o Gerenciador de Dispositivos usa).</summary>
public sealed class WmiDriverSource : IDriverSource
{
    private const int NotConnected = 45;

    public IReadOnlyList<DriverRecord> ReadDrivers()
    {
        var list = new List<DriverRecord>();
        Query(
            "SELECT DeviceID, DeviceName, DeviceClass, Manufacturer, DriverProviderName, DriverVersion, DriverDate, IsSigned, Signer, InfName, HardWareID FROM Win32_PnPSignedDriver",
            item => list.Add(new DriverRecord(
                Text(item, "DeviceID") ?? string.Empty,
                Text(item, "DeviceName"),
                Text(item, "DeviceClass"),
                Text(item, "Manufacturer"),
                Text(item, "DriverProviderName"),
                Text(item, "DriverVersion"),
                Date(item, "DriverDate"),
                item["IsSigned"] as bool?,
                Text(item, "Signer"),
                Text(item, "InfName"),
                Text(item, "HardWareID"))));
        return list;
    }

    public IReadOnlyList<DeviceProblem> ReadProblems()
    {
        var list = new List<DeviceProblem>();
        Query(
            "SELECT PNPDeviceID, Name, PNPClass, Manufacturer, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0",
            item =>
            {
                var code = item["ConfigManagerErrorCode"] is uint value ? (int)value : 0;
                if (code is not 0 and not NotConnected)
                {
                    list.Add(new DeviceProblem(
                        Text(item, "PNPDeviceID") ?? string.Empty,
                        Text(item, "Name"),
                        Text(item, "PNPClass"),
                        Text(item, "Manufacturer"),
                        code));
                }
            });
        return list;
    }

    public ComputerInfo ReadComputer()
    {
        string? manufacturer = null;
        string? model = null;
        Query("SELECT Manufacturer, Model FROM Win32_ComputerSystem", item =>
        {
            manufacturer = Text(item, "Manufacturer");
            model = Text(item, "Model");
        });
        return new ComputerInfo(manufacturer, model);
    }

    private static void Query(string wql, Action<ManagementBaseObject> read)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(wql);
            using var results = searcher.Get();
            foreach (var item in results)
            {
                using (item)
                {
                    try
                    {
                        read(item);
                    }
                    catch (ManagementException)
                    {
                        // Um item com dados quebrados não derruba a lista toda.
                    }
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException
                                       or PlatformNotSupportedException or TypeInitializationException)
        {
            // WMI indisponível: a página mostra a lista vazia com o aviso.
        }
    }

    private static string? Text(ManagementBaseObject item, string name) =>
        item[name]?.ToString() is { } text && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    private static DateTime? Date(ManagementBaseObject item, string name)
    {
        if (Text(item, name) is not { } text)
        {
            return null;
        }

        try
        {
            return ManagementDateTimeConverter.ToDateTime(text);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
