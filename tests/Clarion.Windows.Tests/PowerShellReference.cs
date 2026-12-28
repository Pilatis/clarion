using System.Diagnostics;

namespace Clarion.Windows.Tests;

/// <summary>A referência que não passa pelo Clarion: o que o PowerShell do Windows responde.</summary>
internal static class PowerShellReference
{
    public static string Ask(string command)
    {
        using var shell = Process.Start(new ProcessStartInfo("powershell", ["-NoProfile", "-Command", command]) { RedirectStandardOutput = true })!;
        var text = shell.StandardOutput.ReadToEnd();
        shell.WaitForExit();
        return text.Trim();
    }

    public static string[] Lines(string command) => Ask(command).Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
