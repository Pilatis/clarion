using System.ComponentModel;
using System.Diagnostics;
using Clarion.Core.Security;

namespace Clarion.App.Services;

public enum ScanOutcome
{
    /// <summary>Terminou sem nada pendente (o que foi achado, o Defender já tratou).</summary>
    Finished,

    /// <summary>O Defender terminou dizendo que ficou algo pendente ou que houve erro.</summary>
    NeedsAttention,

    /// <summary>A pessoa recusou o pedido de administrador do Windows.</summary>
    Declined,
    NotAvailable,
}

/// <summary>
/// Pede ao Defender para verificar o PC. Quem roda como administrador é o programa da própria
/// Microsoft, na pasta protegida dele, e não o Clarion.
/// </summary>
public static class DefenderScanner
{
    public static async Task<ScanOutcome> ScanAsync(ScanKind kind)
    {
        try
        {
            using var process = Start(DefenderCommand.ScanArguments(kind));
            if (process is null)
            {
                return ScanOutcome.NotAvailable;
            }

            await process.WaitForExitAsync();
            return process.ExitCode == 0 ? ScanOutcome.Finished : ScanOutcome.NeedsAttention;
        }
        catch (Win32Exception ex)
        {
            return ex.NativeErrorCode == 1223 ? ScanOutcome.Declined : ScanOutcome.NotAvailable;
        }
        catch (InvalidOperationException)
        {
            return ScanOutcome.NeedsAttention; // terminou, mas o Windows não entregou o resultado
        }
    }

    /// <summary>Retorna false se o pedido não pôde ser feito (recusado ou sem o Defender).</summary>
    public static bool RequestCancel()
    {
        try
        {
            using var process = Start(DefenderCommand.CancelArguments);
            return process is not null;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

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

    private static Process? Start(string arguments) => FindExecutable() is { } path
        ? Process.Start(new ProcessStartInfo(path, arguments)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        })
        : null;
}
