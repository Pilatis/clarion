using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Clarion.Core.Native;

namespace Clarion.Core.Processes;

[SupportedOSPlatform("windows")]
public sealed class WindowsProcessActions : IProcessActions
{
    private static readonly string s_self = Process.GetCurrentProcess().ProcessName;

    public bool CanEnd(string processName) =>
        !SystemProcesses.IsProtected(processName) && !string.Equals(processName, s_self, StringComparison.OrdinalIgnoreCase);

    public ProcessActionResult EndProgram(string processName) => !CanEnd(processName)
        ? ProcessActionResult.Refused
        : ForEach(processName, p =>
        {
            p.Kill(entireProcessTree: false);
            return true;
        });

    public ProcessActionResult TrimMemory(string processName) => SystemProcesses.SkipForMemoryTrim(processName)
        ? ProcessActionResult.Refused
        : ForEach(processName, p =>
        {
            var handle = NativeMethods.OpenProcess(
                NativeMethods.ProcessQueryLimitedInformation | NativeMethods.ProcessSetQuota, false, (uint)p.Id);
            if (handle == 0)
            {
                return false;
            }

            try
            {
                return NativeMethods.EmptyWorkingSet(handle);
            }
            finally
            {
                NativeMethods.CloseHandle(handle);
            }
        });

    public ProcessActionResult SetPriority(string processName, ProgramPriority priority) => SystemProcesses.IsProtected(processName)
        ? ProcessActionResult.Refused
        : ForEach(processName, p =>
        {
            p.PriorityClass = priority switch
            {
                ProgramPriority.Low => ProcessPriorityClass.Idle,
                ProgramPriority.BelowNormal => ProcessPriorityClass.BelowNormal,
                ProgramPriority.AboveNormal => ProcessPriorityClass.AboveNormal,
                ProgramPriority.High => ProcessPriorityClass.High,
                _ => ProcessPriorityClass.Normal,
            };
            return true;
        });

    public bool HasLowPriority(string processName) =>
        ForEach(processName, p => p.PriorityClass is ProcessPriorityClass.Idle or ProcessPriorityClass.BelowNormal) is { Affected: > 0, Failed: 0 };

    private static ProcessActionResult ForEach(string processName, Func<Process, bool> action)
    {
        var affected = 0;
        var failed = 0;
        foreach (var process in Process.GetProcessesByName(processName))
        {
            using (process)
            {
                try
                {
                    if (action(process))
                    {
                        affected++;
                    }
                    else
                    {
                        failed++;
                    }
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    failed++; // sem permissão ou o processo já tinha terminado
                }
            }
        }

        return new ProcessActionResult(affected, failed);
    }
}
