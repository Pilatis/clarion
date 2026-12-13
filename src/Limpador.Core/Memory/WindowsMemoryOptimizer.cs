using System.Diagnostics;
using System.Runtime.Versioning;
using Limpador.Core.Native;
using Limpador.Core.Platform;

namespace Limpador.Core.Memory;

/// <summary>
/// Libera memória com as APIs do Windows. Nunca encerra processos: só pede ao
/// Windows que devolva páginas que não estão sendo usadas agora.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsMemoryOptimizer(IElevation elevation) : IMemoryOptimizer
{
    private static readonly HashSet<string> s_systemProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "Memory Compression", "smss", "csrss", "wininit", "winlogon",
        "services", "lsass", "MsMpEng", "audiodg",
    };

    public OptimizerResult Optimize(MemoryCleanTargets targets, IReadOnlyCollection<string> excludedProcesses)
    {
        ArgumentNullException.ThrowIfNull(excludedProcesses);
        var succeeded = MemoryCleanTargets.None;
        var trimmed = 0;
        var skipped = 0;

        if (targets.HasFlag(MemoryCleanTargets.WorkingSets))
        {
            (trimmed, skipped) = TrimWorkingSets(excludedProcesses);
            if (trimmed > 0)
            {
                succeeded |= MemoryCleanTargets.WorkingSets;
            }
        }

        if (elevation.IsAdministrator)
        {
            if (targets.HasFlag(MemoryCleanTargets.SystemFileCache) && FlushSystemFileCache())
            {
                succeeded |= MemoryCleanTargets.SystemFileCache;
            }

            if (targets.HasFlag(MemoryCleanTargets.StandbyList) && PurgeStandbyList())
            {
                succeeded |= MemoryCleanTargets.StandbyList;
            }
        }

        return new OptimizerResult(targets, succeeded, trimmed, skipped);
    }

    private static (int Trimmed, int Skipped) TrimWorkingSets(IReadOnlyCollection<string> excluded)
    {
        var excludedSet = new HashSet<string>(excluded, StringComparer.OrdinalIgnoreCase);
        var currentId = Environment.ProcessId;
        var trimmed = 0;
        var skipped = 0;

        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.Id == currentId || process.Id <= 4
                    || s_systemProcesses.Contains(process.ProcessName)
                    || excludedSet.Contains(process.ProcessName))
                {
                    skipped++;
                    continue;
                }

                var handle = NativeMethods.OpenProcess(
                    NativeMethods.ProcessQueryLimitedInformation | NativeMethods.ProcessSetQuota,
                    false,
                    (uint)process.Id);
                if (handle == 0)
                {
                    skipped++;
                    continue;
                }

                try
                {
                    if (NativeMethods.EmptyWorkingSet(handle))
                    {
                        trimmed++;
                    }
                    else
                    {
                        skipped++;
                    }
                }
                finally
                {
                    NativeMethods.CloseHandle(handle);
                }
            }
        }

        return (trimmed, skipped);
    }

    private static bool FlushSystemFileCache()
    {
        if (!Privileges.TryEnable(Privileges.IncreaseQuota))
        {
            return false;
        }

        // Passar (SIZE_T)-1 nos dois limites pede ao Windows para esvaziar o cache.
        return NativeMethods.SetSystemFileCacheSize(nuint.MaxValue, nuint.MaxValue, 0);
    }

    private static bool PurgeStandbyList()
    {
        if (!Privileges.TryEnable(Privileges.ProfileSingleProcess))
        {
            return false;
        }

        var command = NativeMethods.MemoryPurgeStandbyList;
        return NativeMethods.NtSetSystemInformation(NativeMethods.SystemMemoryListInformation, ref command, sizeof(int)) == 0;
    }
}
