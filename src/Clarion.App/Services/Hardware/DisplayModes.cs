using System.Runtime.InteropServices;

namespace Clarion.App.Services.Hardware;

/// <summary>A resolução e a frequência em uso em cada monitor.</summary>
internal static partial class DisplayModes
{
    // DISPLAY_DEVICEW
    private const int DeviceLength = 840;
    private const int DeviceNameAt = 4;
    private const int DeviceStateAt = 324;
    private const int DeviceIdAt = 328;
    private const uint Attached = 1;
    private const uint InterfaceName = 1;

    // DEVMODEW
    private const int ModeLength = 220;
    private const int ModeSizeAt = 68;
    private const int WidthAt = 172;
    private const int HeightAt = 176;
    private const int FrequencyAt = 184;
    private const int CurrentMode = -1;

    /// <summary>A chave é o caminho do monitor como o WMI escreve, sem o sufixo dele ("DISPLAY\GSM5B55\...").</summary>
    public static IReadOnlyDictionary<string, (int Width, int Height, int Hertz)> Read()
    {
        var modes = new Dictionary<string, (int, int, int)>(StringComparer.OrdinalIgnoreCase);
        var adapter = new byte[DeviceLength];
        var monitor = new byte[DeviceLength];
        var mode = new byte[ModeLength];
        for (uint i = 0; Ask(null, i, adapter, 0); i++)
        {
            if ((BitConverter.ToUInt32(adapter, DeviceStateAt) & Attached) == 0)
            {
                continue;
            }

            var name = Text(adapter, DeviceNameAt, 32);
            Array.Clear(mode);
            BitConverter.TryWriteBytes(mode.AsSpan(ModeSizeAt), (ushort)ModeLength);
            if (!EnumDisplaySettings(name, CurrentMode, mode))
            {
                continue;
            }

            var current = (BitConverter.ToInt32(mode, WidthAt), BitConverter.ToInt32(mode, HeightAt), BitConverter.ToInt32(mode, FrequencyAt));
            for (uint m = 0; Ask(name, m, monitor, InterfaceName); m++)
            {
                // "\\?\DISPLAY#GSM5B55#5&1a2b&0&UID4353#{classe}" vira "DISPLAY\GSM5B55\5&1a2b&0&UID4353"
                if (Text(monitor, DeviceIdAt, 128).Split('#') is [_, var model, var instance, ..])
                {
                    modes[$@"DISPLAY\{model}\{instance}"] = current;
                }
            }
        }

        return modes;
    }

    private static bool Ask(string? device, uint index, byte[] answer, uint flags)
    {
        Array.Clear(answer);
        BitConverter.TryWriteBytes(answer, DeviceLength);
        return EnumDisplayDevices(device, index, answer, flags);
    }

    private static string Text(byte[] data, int offset, int length) =>
        new string(MemoryMarshal.Cast<byte, char>(data.AsSpan(offset, length * 2))).Split('\0')[0];

    [LibraryImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplayDevices(string? device, uint index, [In, Out] byte[] answer, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplaySettings(string device, int mode, [In, Out] byte[] answer);
}
