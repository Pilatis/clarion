using System.Runtime.InteropServices;
using Clarion.Core.Network;

namespace Clarion.App.Services.Connection;

/// <summary>
/// Acesso mínimo ao Wi-Fi do Windows. Usa só consultas que não pedem permissão de localização:
/// por isso não sabe o nome da rede nem lista as redes por perto.
/// </summary>
internal sealed partial class WlanApi : IDisposable
{
    private const int BackgroundScan = 2;
    private const int MediaStreaming = 3;
    private const int InterfaceState = 6;
    private const int ChannelNumber = 8;
    private const int RealtimeQuality = 19;
    private const int Rssi = 0x10000102;
    private const int Connected = 1;

    // WLAN_REALTIME_CONNECTION_QUALITY: seis campos de 4 bytes e depois um bloco por ligação.
    private const int QualityOffset = 4;
    private const int LinkCountOffset = 20;
    private const int FirstLinkFrequencyOffset = 28;

    private readonly IntPtr _handle;

    private WlanApi(IntPtr handle) => _handle = handle;

    /// <summary>Abre o serviço de Wi-Fi. Nulo se o PC não tem Wi-Fi.</summary>
    public static WlanApi? Open()
    {
        try
        {
            return WlanOpenHandle(2, 0, out _, out var handle) == 0 ? new WlanApi(handle) : null;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    public void Dispose() => _ = WlanCloseHandle(_handle, 0);

    public bool IsConnected(Guid adapter) => Query(adapter, InterfaceState) is { Length: >= 4 } state && BitConverter.ToInt32(state) == Connected;

    public WifiSignal? ReadSignal(Guid adapter)
    {
        if (Query(adapter, RealtimeQuality) is { Length: >= LinkCountOffset + 4 } data)
        {
            var hasLink = BitConverter.ToUInt32(data, LinkCountOffset) > 0 && data.Length >= FirstLinkFrequencyOffset + 4;
            return new WifiSignal(
                Math.Clamp(BitConverter.ToInt32(data, QualityOffset), 0, 100),
                (hasLink ? WifiSignal.NormalizeMhz(BitConverter.ToUInt32(data, FirstLinkFrequencyOffset)) : null) ?? FrequencyFromChannel(adapter));
        }

        // Windows mais antigo: força em dBm e número do canal, cada um numa pergunta.
        return Query(adapter, Rssi) is { Length: >= 4 } rssi
            ? new WifiSignal(Math.Clamp(2 * (BitConverter.ToInt32(rssi) + 100), 0, 100), FrequencyFromChannel(adapter))
            : null;
    }

    /// <summary>
    /// Pausa a busca por outras redes e avisa o driver que o atraso importa. O Windows desfaz
    /// sozinho quando o Wi-Fi desconecta ou quando este acesso é fechado.
    /// </summary>
    public bool SetStablePing(Guid adapter, bool on)
    {
        var scan = Set(adapter, BackgroundScan, !on);
        var streaming = Set(adapter, MediaStreaming, on);
        return scan || streaming;
    }

    private int? FrequencyFromChannel(Guid adapter) =>
        Query(adapter, ChannelNumber) is { Length: >= 4 } channel ? WifiSignal.FrequencyFromChannel(BitConverter.ToUInt32(channel)) : null;

    private byte[]? Query(Guid adapter, int opcode)
    {
        if (WlanQueryInterface(_handle, adapter, opcode, 0, out var size, out var data, 0) != 0 || data == 0)
        {
            return null;
        }

        try
        {
            var copy = new byte[size];
            Marshal.Copy(data, copy, 0, copy.Length);
            return copy;
        }
        finally
        {
            WlanFreeMemory(data);
        }
    }

    private bool Set(Guid adapter, int opcode, bool value)
    {
        var data = value ? 1 : 0;
        return WlanSetInterface(_handle, adapter, opcode, sizeof(int), data, 0) == 0;
    }

    [LibraryImport("wlanapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint WlanOpenHandle(uint version, IntPtr reserved, out uint negotiated, out IntPtr handle);

    [LibraryImport("wlanapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint WlanCloseHandle(IntPtr handle, IntPtr reserved);

    [LibraryImport("wlanapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint WlanQueryInterface(IntPtr handle, in Guid adapter, int opcode, IntPtr reserved, out uint size, out IntPtr data, IntPtr valueType);

    [LibraryImport("wlanapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint WlanSetInterface(IntPtr handle, in Guid adapter, int opcode, uint size, in int data, IntPtr reserved);

    [LibraryImport("wlanapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial void WlanFreeMemory(IntPtr memory);
}
