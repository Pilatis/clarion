using System.Runtime.InteropServices;

namespace Clarion.App.Services.Connection;

/// <summary>A economia de energia do Wi-Fi no plano de energia em uso, com o PC na tomada.</summary>
internal static partial class PowerSetting
{
    private static readonly Guid s_wireless = new("19cbb8fa-5279-450e-9fac-8a3d5fedd0c1");
    private static readonly Guid s_powerSaving = new("12bbebe6-58d6-4636-95bb-3217ef867c1a");

    /// <summary>Plano em uso e nível: 0 = desempenho máximo, 3 = economia máxima. Nulo se o PC não tem essa opção.</summary>
    public static (Guid Plan, uint Level)? Read()
    {
        if (PowerGetActiveScheme(0, out var pointer) != 0)
        {
            return null;
        }

        try
        {
            var plan = Marshal.PtrToStructure<Guid>(pointer);
            return PowerReadACValueIndex(0, plan, s_wireless, s_powerSaving, out var level) == 0 && level <= 3 ? (plan, level) : null;
        }
        finally
        {
            _ = LocalFree(pointer);
        }
    }

    public static bool Write(Guid plan, uint level)
    {
        if (PowerWriteACValueIndex(0, plan, s_wireless, s_powerSaving, level) != 0)
        {
            return false;
        }

        // Reaplicar o plano só se ele for o que está em uso: trocar o plano da pessoa não é o combinado.
        return Read() is not { } now || now.Plan != plan || PowerSetActiveScheme(0, plan) == 0;
    }

    [LibraryImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);

    [LibraryImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PowerSetActiveScheme(IntPtr root, in Guid scheme);

    [LibraryImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PowerReadACValueIndex(IntPtr root, in Guid scheme, in Guid group, in Guid setting, out uint value);

    [LibraryImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint PowerWriteACValueIndex(IntPtr root, in Guid scheme, in Guid group, in Guid setting, uint value);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr LocalFree(IntPtr memory);
}
