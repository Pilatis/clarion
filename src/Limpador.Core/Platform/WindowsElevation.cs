using System.Runtime.Versioning;
using System.Security.Principal;

namespace Limpador.Core.Platform;

[SupportedOSPlatform("windows")]
public sealed class WindowsElevation : IElevation
{
    public bool IsAdministrator { get; } = Check();

    private static bool Check()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
