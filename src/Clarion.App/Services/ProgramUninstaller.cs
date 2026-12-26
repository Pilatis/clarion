using System.ComponentModel;
using System.Diagnostics;
using Clarion.Core.Programs;
using Clarion.Core.Startup;

namespace Clarion.App.Services;

public enum UninstallStart
{
    /// <summary>O desinstalador do programa abriu e já fechou.</summary>
    Finished,

    /// <summary>A pessoa disse não na janela de administrador do Windows.</summary>
    Cancelled,

    /// <summary>O desinstalador não abriu.</summary>
    Failed,
}

/// <summary>
/// Abre o desinstalador do próprio programa (o mesmo do Painel de Controle) e espera ele fechar.
/// O Clarion nunca apaga os arquivos de um programa por conta própria.
/// </summary>
public sealed class ProgramUninstaller
{
    private const int ErrorCancelled = 1223;

    public async Task<UninstallStart> RunAsync(InstalledProgram program, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(program);
        var (file, arguments) = Split(program.UninstallCommand);
        try
        {
            using var process = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = true });
            if (process is null)
            {
                return UninstallStart.Finished;
            }

            await process.WaitForExitAsync(token).ConfigureAwait(true);
            return UninstallStart.Finished;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return UninstallStart.Cancelled;
        }
        catch (OperationCanceledException)
        {
            return UninstallStart.Finished;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return UninstallStart.Failed;
        }
    }

    /// <summary>Separa o executável dos argumentos: "C:\x\unins000.exe" /SILENT.</summary>
    public static (string File, string Arguments) Split(string command)
    {
        var text = Environment.ExpandEnvironmentVariables(command.Trim());
        var exe = CommandLine.ExtractExecutable(text) ?? text;
        var index = text.IndexOf(exe, StringComparison.OrdinalIgnoreCase);
        var rest = index >= 0 ? text[(index + exe.Length)..] : string.Empty;
        return (exe, rest.TrimStart('"').Trim());
    }
}
