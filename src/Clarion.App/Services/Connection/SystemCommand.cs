using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Clarion.App.Services.Connection;

/// <summary>Roda ferramentas do próprio Windows sem mostrar janela. Só programas da pasta do sistema.</summary>
internal static class SystemCommand
{
    private static readonly string s_system = Environment.GetFolderPath(Environment.SpecialFolder.System);

    /// <summary>Roda e devolve se deu certo e o que a ferramenta escreveu. Passou do tempo, conta como falha.</summary>
    public static async Task<(bool Ok, string Output)> RunAsync(string tool, IEnumerable<string> arguments, TimeSpan limit, CancellationToken cancellation = default)
    {
        var start = new ProcessStartInfo(Path.Combine(s_system, tool))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = s_system,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        Process? process = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(limit);
        try
        {
            process = Process.Start(start);
            if (process is null)
            {
                return (false, string.Empty);
            }

            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            var text = await output.ConfigureAwait(false);
            await errors.ConfigureAwait(false);
            return (process.ExitCode == 0, text);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            cancellation.ThrowIfCancellationRequested();
            return (false, string.Empty);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
        {
            return (false, string.Empty);
        }
        finally
        {
            process?.Dispose();
        }
    }

    public static async Task<bool> NetshAsync(string arguments, CancellationToken cancellation = default) =>
        (await RunAsync("netsh.exe", arguments.Split(' '), TimeSpan.FromSeconds(20), cancellation).ConfigureAwait(false)).Ok;

    /// <summary>
    /// Roda um trecho de PowerShell. Um erro em qualquer linha conta como falha, e a saída vem em UTF-8.
    /// Textos de fora entram sempre por <see cref="Quote"/>.
    /// </summary>
    public static Task<(bool Ok, string Output)> PowerShellAsync(string script, CancellationToken cancellation = default) =>
        RunAsync(
            @"WindowsPowerShell\v1.0\powershell.exe",
            ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command",
                "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; try { "
                + script + " } catch { exit 1 }"],
            TimeSpan.FromSeconds(45),
            cancellation);

    /// <summary>Um texto entre aspas simples do PowerShell, que não interpreta nada dentro delas.</summary>
    public static string Quote(string value)
    {
        var text = new StringBuilder("'");
        foreach (var c in value)
        {
            // O PowerShell trata as aspas tipográficas como aspas comuns: dobra todas.
            text.Append(c is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B' ? new string(c, 2) : c.ToString());
        }

        return text.Append('\'').ToString();
    }

    private static void Kill(Process? process)
    {
        try
        {
            process?.Kill(entireProcessTree: true);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            // Já terminou.
        }
    }
}
