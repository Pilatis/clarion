using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Limpador.Core.Native;

namespace Limpador.Core.Cleaning;

[SupportedOSPlatform("windows")]
public sealed class WindowsRecycleBin : IRecycleBin
{
    public RecycleBinInfo Query()
    {
        var info = new NativeMethods.ShQueryRbInfo { Size = (uint)Marshal.SizeOf<NativeMethods.ShQueryRbInfo>() };
        var result = NativeMethods.SHQueryRecycleBin(null, ref info);
        return result == 0 ? new RecycleBinInfo(info.SizeBytes, info.NumItems) : new RecycleBinInfo(0, 0);
    }

    public bool Empty()
    {
        if (Query().ItemCount == 0)
        {
            return true;
        }

        var flags = NativeMethods.SherbNoConfirmation | NativeMethods.SherbNoProgressUi | NativeMethods.SherbNoSound;
        return NativeMethods.SHEmptyRecycleBin(0, null, flags) == 0;
    }
}
