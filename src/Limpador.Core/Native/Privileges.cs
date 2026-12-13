using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Limpador.Core.Native;

/// <summary>Liga privilégios do token do processo atual (exige administrador).</summary>
[SupportedOSPlatform("windows")]
internal static class Privileges
{
    internal const string ProfileSingleProcess = "SeProfileSingleProcessPrivilege";
    internal const string IncreaseQuota = "SeIncreaseQuotaPrivilege";

    internal static bool TryEnable(string privilege)
    {
        if (!NativeMethods.OpenProcessToken(
                NativeMethods.GetCurrentProcess(),
                NativeMethods.TokenAdjustPrivileges | NativeMethods.TokenQuery,
                out var token))
        {
            return false;
        }

        try
        {
            if (!NativeMethods.LookupPrivilegeValue(null, privilege, out var luid))
            {
                return false;
            }

            var state = new NativeMethods.TokenPrivileges
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = NativeMethods.SePrivilegeEnabled,
            };

            // AdjustTokenPrivileges retorna true mesmo sem conceder; ERROR_NOT_ALL_ASSIGNED = 1300.
            return NativeMethods.AdjustTokenPrivileges(token, false, ref state, 0, 0, 0)
                && Marshal.GetLastPInvokeError() == 0;
        }
        finally
        {
            NativeMethods.CloseHandle(token);
        }
    }
}
