using System.Runtime.InteropServices;
using Clarion.Core.Hardware;
using Clarion.Core.Platform;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32.SafeHandles;

namespace Clarion.App.Services.Hardware;

/// <summary>
/// Lê a temperatura do processador. O Windows não entrega esse número: quem lê o sensor é o driver
/// PawnIO, e quem entende cada modelo de processador é a biblioteca LibreHardwareMonitor.
/// </summary>
public sealed partial class ProcessorHeat(IElevation elevation) : IDisposable
{
    private const string Device = @"\\?\GLOBALROOT\Device\PawnIO";

    private readonly Lock _gate = new();
    private Computer? _computer;
    private bool _disposed;

    /// <summary>Pode demorar na primeira vez, que reconhece o processador: nunca na tela.</summary>
    public ProcessorStatus Read()
    {
        lock (_gate)
        {
            if (!PawnIoDriver.IsInstalled)
            {
                Close(); // outro programa pode ter removido
                return new ProcessorStatus(PawnIoDriver.IsSupported ? ProcessorHeatState.DriverMissing : ProcessorHeatState.Unsupported);
            }

            var ours = PawnIoDriver.IsOurs;
            if (!elevation.IsAdministrator)
            {
                return new ProcessorStatus(ProcessorHeatState.NeedsAdministrator, CanRemoveDriver: ours);
            }

            if (_disposed || (_computer is null && !DriverAnswers()))
            {
                return new ProcessorStatus(ProcessorHeatState.DriverStopped, CanRemoveDriver: ours);
            }

            var (now, maximum) = ProcessorStatus.FromSensors(Sensors());
            return new ProcessorStatus(now is null ? ProcessorHeatState.Silent : ProcessorHeatState.Reading, now, maximum, ours);
        }
    }

    public DriverOutcome InstallDriver()
    {
        lock (_gate)
        {
            return PawnIoDriver.Install(AppContext.BaseDirectory);
        }
    }

    public DriverOutcome RemoveDriver()
    {
        lock (_gate)
        {
            Close(); // com o driver em uso, o Windows só o removeria depois de reiniciar
            return PawnIoDriver.Uninstall();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            Close();
        }
    }

    private List<KeyValuePair<string, float?>> Sensors()
    {
        if (_computer is null)
        {
            var computer = new Computer { IsCpuEnabled = true };
            try
            {
                computer.Open();
            }
            catch
            {
                computer.Close(); // solta o driver: a próxima leitura tenta do começo
                throw;
            }

            _computer = computer;
        }

        var sensors = new List<KeyValuePair<string, float?>>();
        foreach (var processor in _computer.Hardware.Where(h => h.HardwareType == HardwareType.Cpu))
        {
            processor.Update();
            sensors.AddRange(processor.Sensors.Where(s => s.SensorType == SensorType.Temperature).Select(s => KeyValuePair.Create(s.Name, s.Value)));
        }

        return sensors;
    }

    private void Close()
    {
        _computer?.Close();
        _computer = null;
    }

    private static bool DriverAnswers()
    {
        const uint readWrite = 0xC0000000;
        const uint shared = 3;
        const uint openExisting = 3;
        using var device = CreateFile(Device, readWrite, shared, 0, openExisting, 0, 0);
        return !device.IsInvalid;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);
}
