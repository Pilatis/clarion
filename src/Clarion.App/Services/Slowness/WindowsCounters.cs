using System.Runtime.InteropServices;

namespace Clarion.App.Services.Slowness;

/// <summary>Um contador de desempenho do Windows, pelo nome em inglês, que vale em qualquer idioma.</summary>
internal enum WindowsCounter
{
    DiskIdle,
    DiskResponse,
    PagesInput,
    ProcessorSpeed,
}

/// <summary>
/// Os contadores que o Monitor de Desempenho do Windows usa. A média vale do momento em que foi
/// aberto até <see cref="Finish"/>: são só duas leituras, sem peso no meio.
/// </summary>
internal sealed partial class WindowsCounters : IDisposable
{
    private const uint AsDouble = 0x0200;
    private const uint AllowAbove100 = 0x8000;

    private readonly Dictionary<WindowsCounter, nint> _counters = [];
    private nint _query;

    private WindowsCounters(nint query) => _query = query;

    /// <summary>Começa a contar. Um contador que o PC não tem fica de fora, sem atrapalhar os outros.</summary>
    /// <param name="drive">Letra do disco, como "C:".</param>
    public static WindowsCounters? Start(string drive)
    {
        try
        {
            if (PdhOpenQuery(null, 0, out var query) != 0)
            {
                return null;
            }

            var counters = new WindowsCounters(query);
            counters.Add(WindowsCounter.DiskIdle, $@"\LogicalDisk({drive})\% Idle Time");
            counters.Add(WindowsCounter.DiskResponse, $@"\LogicalDisk({drive})\Avg. Disk sec/Transfer");
            counters.Add(WindowsCounter.PagesInput, @"\Memory\Pages Input/sec");
            counters.Add(WindowsCounter.ProcessorSpeed, @"\Processor Information(_Total)\% Processor Performance");
            _ = PdhCollectQueryData(query);
            return counters;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Fecha o período medido.</summary>
    public void Finish() => _ = PdhCollectQueryData(_query);

    /// <summary>A média do período. Nulo se o Windows não tem o número.</summary>
    public double? Read(WindowsCounter counter) =>
        _counters.TryGetValue(counter, out var handle)
        && PdhGetFormattedCounterValue(handle, AsDouble | AllowAbove100, 0, out var value) == 0
        && value.Status <= 1
        && double.IsFinite(value.Number)
            ? value.Number
            : null;

    public void Dispose()
    {
        if (_query != 0)
        {
            _ = PdhCloseQuery(_query);
            _query = 0;
            _counters.Clear();
        }
    }

    private void Add(WindowsCounter counter, string path)
    {
        if (PdhAddEnglishCounter(_query, path, 0, out var handle) == 0)
        {
            _counters[counter] = handle;
        }
    }

    /// <summary>PDH_FMT_COUNTERVALUE: a situação (0 ou 1 = válido) e o número, alinhado em 8 bytes.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct CounterValue
    {
        [FieldOffset(0)]
        public uint Status;

        [FieldOffset(8)]
        public double Number;
    }

    [LibraryImport("pdh.dll", EntryPoint = "PdhOpenQueryW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PdhOpenQuery(string? source, nint userData, out nint query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PdhAddEnglishCounter(nint query, string path, nint userData, out nint counter);

    [LibraryImport("pdh.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PdhCollectQueryData(nint query);

    [LibraryImport("pdh.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PdhGetFormattedCounterValue(nint counter, uint format, nint type, out CounterValue value);

    [LibraryImport("pdh.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PdhCloseQuery(nint query);
}
