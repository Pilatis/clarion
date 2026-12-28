using System.Runtime.InteropServices;
using Clarion.Core.Hardware;

namespace Clarion.App.Services.Hardware;

/// <summary>
/// Lê a temperatura das placas de vídeo pelo mesmo caminho do Gerenciador de Tarefas (o driver de
/// vídeo informa ao Windows). Funciona com NVIDIA, AMD e Intel sem programa do fabricante.
/// </summary>
internal static unsafe partial class GpuReader
{
    private const int RegistryInfo = 8;
    private const int AdapterType = 15;
    private const int PerfData = 62;
    private const int PerfDataCaps = 63;
    private const uint SoftwareDevice = 1 << 2;
    private const int NameLength = 260;

    public static IReadOnlyList<GpuStatus> Read()
    {
        try
        {
            uint count = 0;
            var list = new AdapterList { Count = 0, Adapters = null };
            if (D3DKMTEnumAdapters2(&list) != 0 || (count = list.Count) == 0)
            {
                return [];
            }

            var adapters = new AdapterInfo[count];
            fixed (AdapterInfo* pointer = adapters)
            {
                list.Adapters = pointer;
                if (D3DKMTEnumAdapters2(&list) != 0)
                {
                    return [];
                }
            }

            var gpus = new List<GpuStatus>();
            foreach (var adapter in adapters.AsSpan(0, (int)Math.Min(list.Count, count)))
            {
                var handle = adapter.Handle;
                try
                {
                    if (Describe(handle) is { } gpu)
                    {
                        gpus.Add(gpu);
                    }
                }
                finally
                {
                    _ = D3DKMTCloseAdapter(&handle);
                }
            }

            return gpus;
        }
        catch (EntryPointNotFoundException)
        {
            return []; // Windows antigo demais para informar
        }
    }

    private static GpuStatus? Describe(uint handle)
    {
        uint type;
        if (!Ask(handle, AdapterType, &type, sizeof(uint)) || (type & SoftwareDevice) != 0)
        {
            return null;
        }

        var names = stackalloc char[NameLength * 4];
        if (!Ask(handle, RegistryInfo, names, NameLength * 4 * sizeof(char)) || new string(names).Trim() is not { Length: > 0 } name)
        {
            return null;
        }

        PerformanceData data = default;
        PerformanceCaps caps = default;
        var hasData = Ask(handle, PerfData, &data, sizeof(PerformanceData));
        var hasCaps = Ask(handle, PerfDataCaps, &caps, sizeof(PerformanceCaps));

        // Os graus vêm em décimos; 0 quer dizer que a placa não informa.
        return new GpuStatus(
            name,
            hasData ? Temperature.Plausible((int)Math.Round(data.Temperature / 10.0)) : null,
            hasCaps ? Temperature.Plausible((int)(caps.TemperatureWarning / 10)) : null,
            hasData && data.FanRpm is > 0 and < 20_000 ? (int)data.FanRpm : null);
    }

    private static bool Ask(uint adapter, int type, void* data, int size)
    {
        var query = new Query { Adapter = adapter, Type = type, Data = data, Size = (uint)size };
        return D3DKMTQueryAdapterInfo(&query) == 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdapterInfo
    {
        public uint Handle;
        public uint LuidLow;
        public int LuidHigh;
        public uint Sources;
        public int PrecisePresent;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdapterList
    {
        public uint Count;
        public AdapterInfo* Adapters;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Query
    {
        public uint Adapter;
        public int Type;
        public void* Data;
        public uint Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PerformanceData
    {
        public uint PhysicalAdapter;
        public ulong MemoryFrequency;
        public ulong MaxMemoryFrequency;
        public ulong MaxMemoryFrequencyOverclocked;
        public ulong MemoryBandwidth;
        public ulong PcieBandwidth;
        public uint FanRpm;
        public uint Power;
        public uint Temperature;
        public byte PowerStateOverride;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PerformanceCaps
    {
        public uint PhysicalAdapter;
        public ulong MaxMemoryBandwidth;
        public ulong MaxPcieBandwidth;
        public uint MaxFanRpm;
        public uint TemperatureMax;
        public uint TemperatureWarning;
    }

    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int D3DKMTEnumAdapters2(AdapterList* list);

    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int D3DKMTQueryAdapterInfo(Query* query);

    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int D3DKMTCloseAdapter(uint* adapter);
}
