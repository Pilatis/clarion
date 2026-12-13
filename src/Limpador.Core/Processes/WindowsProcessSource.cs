using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Limpador.Core.Native;

namespace Limpador.Core.Processes;

/// <summary>Lê os processos pelo <see cref="Process"/> e o caminho do executável pela API do Windows.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsProcessSource : IProcessSource
{
    public IReadOnlyList<ProcessSample> Capture()
    {
        var samples = new List<ProcessSample>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    samples.Add(new ProcessSample(
                        process.Id,
                        process.ProcessName,
                        process.WorkingSet64,
                        ReadProcessorTime(process),
                        ReadPath(process.Id)));
                }
                catch (InvalidOperationException)
                {
                    // O processo terminou enquanto era lido.
                }
            }
        }

        return samples;
    }

    private static TimeSpan ReadProcessorTime(Process process)
    {
        try
        {
            return process.TotalProcessorTime;
        }
        catch (Win32Exception)
        {
            return TimeSpan.Zero; // processos protegidos não deixam ler
        }
    }

    private static unsafe string? ReadPath(int processId)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, (uint)processId);
        if (handle == 0)
        {
            return null;
        }

        try
        {
            var buffer = stackalloc char[1024];
            uint size = 1024;
            return NativeMethods.QueryFullProcessImageName(handle, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }
}
