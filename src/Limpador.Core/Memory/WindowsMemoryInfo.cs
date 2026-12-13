using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Limpador.Core.Native;

namespace Limpador.Core.Memory;

[SupportedOSPlatform("windows")]
public sealed class WindowsMemoryInfo : IMemoryInfo
{
    public (ulong TotalBytes, ulong AvailableBytes) Read()
    {
        var status = new NativeMethods.MemoryStatusEx { Length = (uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>() };
        if (!NativeMethods.GlobalMemoryStatusEx(ref status))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        return (status.TotalPhys, status.AvailPhys);
    }
}
