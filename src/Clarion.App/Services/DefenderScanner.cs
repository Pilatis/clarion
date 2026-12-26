using System.ComponentModel;
using System.Diagnostics;
using Clarion.Core.Security;

namespace Clarion.App.Services;

/// <summary>Como terminou um pedido ao Defender.</summary>
public enum DefenderOutcome
{
    Done,

    /// <summary>O Defender respondeu que ficou algo pendente ou que houve erro.</summary>
    Failed,

    /// <summary>A pessoa recusou o pedido de administrador do Windows.</summary>
    Declined,
    NotAvailable,
}

/// <summary>
/// Faz pedidos ao Defender. Quem roda como administrador é sempre um programa da própria Microsoft, na
/// pasta protegida dele, e não o Clarion.
/// </summary>
public static class DefenderScanner
{
    public static Task<DefenderOutcome> ScanAsync(ScanKind kind) => RunAsync(FindExecutable(), DefenderCommand.ScanArguments(kind));

    public static Task<DefenderOutcome> ScanPathAsync(string path) => RunAsync(FindExecutable(), DefenderCommand.ScanArguments(path));

    public static Task<DefenderOutcome> RestoreAsync(ThreatDetection item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return RunAsync(FindExecutable(), DefenderCommand.RestoreArguments(item.Path, item.ThreatName));
    }

    public static Task<DefenderOutcome> UpdateAsync() => RunAsync(FindExecutable(), DefenderCommand.UpdateArguments);

    public static Task<DefenderOutcome> RemoveThreatsAsync() => RunAsync(FindPowerShell(), DefenderCommand.RemoveThreatsScript);

    /// <summary>O Windows reinicia logo depois.</summary>
    public static Task<DefenderOutcome> ScanOfflineAsync() => RunAsync(FindPowerShell(), DefenderCommand.OfflineScanScript);

    public static async Task<bool> CancelAsync() => await RunAsync(FindExecutable(), DefenderCommand.CancelArguments) == DefenderOutcome.Done;

    public static string? FindExecutable()
    {
        var platform = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows Defender", "Platform");
        try
        {
            if (Directory.Exists(platform)
                && DefenderCommand.NewestPlatform(Directory.EnumerateDirectories(platform).Select(d => Path.GetFileName(d))) is { } newest)
            {
                var path = Path.Combine(platform, newest, DefenderCommand.FileName);
                if (File.Exists(path))
                {
                    return path;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sem acesso à pasta da plataforma: usa a cópia que vem com o Windows.
        }

        var builtIn = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender", DefenderCommand.FileName);
        return File.Exists(builtIn) ? builtIn : null;
    }

    private static string? FindPowerShell()
    {
        var path = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        return File.Exists(path) ? path : null;
    }

    private static async Task<DefenderOutcome> RunAsync(string? program, string? arguments)
    {
        if (program is null || arguments is null)
        {
            return DefenderOutcome.NotAvailable;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, arguments)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (process is null)
            {
                return DefenderOutcome.NotAvailable;
            }

            await process.WaitForExitAsync();
            return process.ExitCode == 0 ? DefenderOutcome.Done : DefenderOutcome.Failed;
        }
        catch (Win32Exception ex)
        {
            return ex.NativeErrorCode == 1223 ? DefenderOutcome.Declined : DefenderOutcome.NotAvailable;
        }
        catch (InvalidOperationException)
        {
            return DefenderOutcome.Failed; // terminou, mas o Windows não entregou o resultado
        }
    }
}
