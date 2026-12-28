using System.Runtime.InteropServices;
using Clarion.Core.Slowness;

namespace Clarion.App.Services;

/// <summary>O plano de energia do Windows e a economia de bateria.</summary>
internal static partial class PowerPlan
{
    private static readonly Guid s_saver = new("a1841308-3541-4fab-bc81-f71556f20b4a");
    private static readonly Guid s_balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");

    /// <summary>O plano em uso. Nulo se o Windows não informou.</summary>
    public static Guid? Active()
    {
        if (PowerGetActiveScheme(0, out var pointer) != 0)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStructure<Guid>(pointer);
        }
        finally
        {
            _ = LocalFree(pointer);
        }
    }

    public static bool Use(Guid plan) => PowerSetActiveScheme(0, plan) == 0;

    /// <summary>Troca para o plano Equilibrado, o padrão do Windows.</summary>
    public static bool UseBalanced() => Use(s_balanced);

    /// <summary>A economia que está segurando o processador agora, se houver.</summary>
    public static PowerLimit Limit() =>
        GetSystemPowerStatus(out var status) && status.BatterySaver == 1 ? PowerLimit.BatterySaver
        : Active() == s_saver ? PowerLimit.SaverPlan
        : PowerLimit.None;

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte AcLine;
        public byte BatteryFlag;
        public byte BatteryPercent;
        public byte BatterySaver;
        public uint BatteryTime;
        public uint BatteryFullTime;
    }

    [LibraryImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);

    [LibraryImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PowerSetActiveScheme(IntPtr root, in Guid scheme);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr LocalFree(IntPtr memory);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out PowerStatus status);
}
