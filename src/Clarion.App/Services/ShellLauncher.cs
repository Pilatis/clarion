using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Clarion.Core.Platform;

namespace Clarion.App.Services;

/// <summary>
/// Abre sites, pastas, arquivos e telas do Windows. Como o Clarion roda como administrador,
/// abrir direto daria administrador também ao navegador ou ao programa do arquivo. Por isso,
/// quando o Clarion está elevado, quem abre é o Explorador do Windows, que roda como usuário comum.
/// </summary>
public static class ShellLauncher
{
    private static readonly bool s_elevated = new WindowsElevation().IsAdministrator;

    public static void Open(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        try
        {
            if (s_elevated)
            {
                Process.Start(new ProcessStartInfo(ExplorerPath, Quote(target)) { UseShellExecute = false })?.Dispose();
            }
            else
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
            }
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            // Sem programa para abrir: não trava o app.
        }
    }

    /// <summary>Abre o Explorador com o arquivo já selecionado.</summary>
    public static void Select(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            Process.Start(new ProcessStartInfo(ExplorerPath, $"/select,{Quote(path)}") { UseShellExecute = false })?.Dispose();
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            // Explorador indisponível.
        }
    }

    private static string ExplorerPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    private static string Quote(string value) => $"\"{value.Replace("\"", string.Empty, StringComparison.Ordinal)}\"";
}
