using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Clarion.Core.Native;

namespace Clarion.Core.Processes;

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

    /// <summary>
    /// Tempo de CPU pelo GetProcessTimes com acesso limitado: funciona também para processos do
    /// sistema e programas abertos como administrador, que o <see cref="Process.TotalProcessorTime"/>
    /// não deixa ler (ele pede acesso completo). Nulo só quando nem assim dá.
    /// </summary>
    private static TimeSpan? ReadProcessorTime(Process process)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, (uint)process.Id);
        if (handle != 0)
        {
            try
            {
                if (NativeMethods.GetProcessTimes(handle, out _, out _, out var kernel, out var user))
                {
                    return TimeSpan.FromTicks(kernel + user);
                }
            }
            finally
            {
                NativeMethods.CloseHandle(handle);
            }
        }

        try
        {
            return process.TotalProcessorTime;
        }
        catch (Win32Exception)
        {
            return null;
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
