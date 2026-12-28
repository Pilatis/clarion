using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Parsers.Kernel;
using Microsoft.Diagnostics.Tracing.Session;
using Microsoft.Win32.SafeHandles;

namespace Clarion.App.Services.Slowness;

/// <summary>
/// Quem lê e grava num disco, pelos avisos do próprio Windows (ETW): o processo e o tamanho de cada
/// acesso. Não vê nomes nem conteúdo de arquivos. Só escuta durante a medição.
/// </summary>
internal sealed partial class DiskUsers : IDisposable
{
    private const string SessionName = "Clarion-Disco";
    private const uint GetDeviceNumber = 0x002D1080;

    private readonly Lock _gate = new();
    private readonly Dictionary<int, long> _bytes = [];
    private readonly TraceEventSession _session;
    private readonly uint? _disk;

    private DiskUsers(TraceEventSession session, uint? disk)
    {
        _session = session;
        _disk = disk;
    }

    /// <summary>Começa a escutar. Nulo se o Windows não deixou.</summary>
    /// <param name="drive">Letra do disco, como "C:".</param>
    public static DiskUsers? Start(string drive)
    {
        TraceEventSession? session = null;
        try
        {
            session = new TraceEventSession(SessionName) { StopOnDispose = true, BufferSizeMB = 16 };

            // Os avisos do disco dizem a thread; os de thread dizem de que processo ela é.
            session.EnableKernelProvider(KernelTraceEventParser.Keywords.DiskIO | KernelTraceEventParser.Keywords.Thread | KernelTraceEventParser.Keywords.Process);
            var users = new DiskUsers(session, DiskNumber(drive));
            var source = session.Source;
            source.Kernel.DiskIORead += users.Count;
            source.Kernel.DiskIOWrite += users.Count;
            new Thread(() => Listen(source)) { IsBackground = true, Name = "Clarion.Disco" }.Start();
            return users;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or COMException or Win32Exception or DllNotFoundException
                                          or EntryPointNotFoundException or InvalidOperationException or ArgumentException or NotImplementedException)
        {
            session?.Dispose();
            return null;
        }
    }

    /// <summary>
    /// O programa que mais usou o disco e a parte dele no total. Nulo se ninguém usou ou se foi o
    /// próprio sistema, que grava em nome de todos.
    /// </summary>
    public (string Name, double Share)? Top()
    {
        Dictionary<int, long> bytes;
        lock (_gate)
        {
            bytes = new(_bytes);
        }

        var total = bytes.Values.Sum();
        var top = bytes
            .GroupBy(b => NameOf(b.Key), b => b.Value, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: g.Key, Bytes: g.Sum()))
            .OrderByDescending(g => g.Bytes)
            .FirstOrDefault();
        return total > 0 && top.Name is { Length: > 0 } ? (top.Name, (double)top.Bytes / total) : null;
    }

    public void Dispose() => _session.Dispose();

    private void Count(DiskIOTraceData data)
    {
        if (_disk is { } disk && data.DiskNumber != disk)
        {
            return;
        }

        lock (_gate)
        {
            _bytes[data.ProcessID] = _bytes.GetValueOrDefault(data.ProcessID) + data.TransferSize;
        }
    }

    private static void Listen(TraceEventDispatcher source)
    {
        try
        {
            source.Process();
        }
        catch (Exception error) when (error is COMException or Win32Exception or ObjectDisposedException or InvalidOperationException)
        {
            // A sessão foi fechada.
        }
    }

    /// <summary>Vazio para o sistema e para processos que já fecharam.</summary>
    private static string NameOf(int id)
    {
        if (id is <= 4)
        {
            return string.Empty;
        }

        try
        {
            using var process = Process.GetProcessById(id);
            return process.ProcessName;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>Em que disco físico fica a letra. Nulo se são vários ou se o Windows não disse.</summary>
    private static uint? DiskNumber(string drive)
    {
        using var volume = CreateFile($@"\\.\{drive}", 0, FileShare.ReadWrite, 0, FileMode.Open, 0, 0);
        return !volume.IsInvalid && DeviceIoControl(volume, GetDeviceNumber, 0, 0, out var device, (uint)Marshal.SizeOf<DeviceNumber>(), out _, 0)
            ? device.Number
            : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceNumber
    {
        public uint Type;
        public uint Number;
        public uint Partition;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial SafeFileHandle CreateFile(string name, uint access, FileShare share, nint security, FileMode mode, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(
        SafeFileHandle device, uint code, nint input, uint inputSize, out DeviceNumber output, uint outputSize, out uint returned, nint overlapped);
}
