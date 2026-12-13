using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using Limpador.Core.Platform;

namespace Limpador.App.Services;

/// <summary>Reinicia o app como administrador quando o usuário pede.</summary>
public sealed class ElevationService(IElevation elevation)
{
    public bool IsAdministrator => elevation.IsAdministrator;

    /// <summary>Retorna false se o usuário recusou o pedido do Windows.</summary>
    public bool RestartAsAdministrator(string page)
    {
        if (Environment.ProcessPath is not { } path)
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = $"--page {page}",
            });
        }
        catch (Win32Exception)
        {
            return false;
        }

        App.ExitRequested = true;
        Application.Current.Shutdown();
        return true;
    }
}
