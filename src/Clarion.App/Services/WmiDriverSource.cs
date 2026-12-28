using Clarion.Core.Drivers;

namespace Clarion.App.Services;

/// <summary>Lê drivers, dispositivos com problema e o modelo do PC pelo WMI (o mesmo que o Gerenciador de Dispositivos usa).</summary>
public sealed class WmiDriverSource : IDriverSource
{
    private const int NotConnected = 45;

    public IReadOnlyList<DriverRecord> ReadDrivers()
    {
        var list = new List<DriverRecord>();
        Wmi.Query(
            "SELECT DeviceID, DeviceName, DeviceClass, Manufacturer, DriverProviderName, DriverVersion, DriverDate, IsSigned, Signer, InfName, HardWareID FROM Win32_PnPSignedDriver",
            item => list.Add(new DriverRecord(
                item.Text("DeviceID") ?? string.Empty,
                item.Text("DeviceName"),
                item.Text("DeviceClass"),
                item.Text("Manufacturer"),
                item.Text("DriverProviderName"),
                item.Text("DriverVersion"),
                item.Date("DriverDate"),
                item["IsSigned"] as bool?,
                item.Text("Signer"),
                item.Text("InfName"),
                item.Text("HardWareID"))));
        return list;
    }

    public IReadOnlyList<DeviceProblem> ReadProblems()
    {
        var list = new List<DeviceProblem>();
        Wmi.Query(
            "SELECT PNPDeviceID, Name, PNPClass, Manufacturer, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0",
            item =>
            {
                var code = item["ConfigManagerErrorCode"] is uint value ? (int)value : 0;
                if (code is not 0 and not NotConnected)
                {
                    list.Add(new DeviceProblem(
                        item.Text("PNPDeviceID") ?? string.Empty,
                        item.Text("Name"),
                        item.Text("PNPClass"),
                        item.Text("Manufacturer"),
                        code));
                }
            });
        return list;
    }

    public ComputerInfo ReadComputer()
    {
        string? manufacturer = null;
        string? model = null;
        Wmi.Query("SELECT Manufacturer, Model FROM Win32_ComputerSystem", item =>
        {
            manufacturer = item.Text("Manufacturer");
            model = item.Text("Model");
        });
        return new ComputerInfo(manufacturer, model);
    }
}
