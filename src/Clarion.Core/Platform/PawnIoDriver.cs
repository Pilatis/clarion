using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace Clarion.Core.Platform;

/// <summary>Como terminou a instalação ou a remoção do driver.</summary>
public enum DriverOutcome
{
    Done,

    /// <summary>Deu certo, mas o Windows só termina depois de reiniciar.</summary>
    NeedsRestart,

    /// <summary>O instalador do driver não está na pasta do Clarion.</summary>
    Missing,

    Failed,
}

/// <summary>
/// O PawnIO, driver livre e assinado que deixa ler o sensor do processador. O instalador oficial vai sem
/// nenhuma mudança na pasta do Clarion e só abre se a impressão digital for a da versão conferida.
///
/// Este arquivo também é compilado no instalador do Clarion, que usa o .NET Framework.
/// </summary>
#if NET
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
public static class PawnIoDriver
{
    public const string SetupName = "PawnIO_setup.exe";
    public const string SetupSha256 = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032";

    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";
    private const string WindowsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    private const string ClarionKey = @"SOFTWARE\Clarion";
    private const string OwnerValue = "PawnIO";
    private const string Ours = "instalado";
    private const string Removed = "removido";
    private const int OldestBuild = 17763;
    private const int RestartRequired = 3010;
    private static readonly TimeSpan s_patience = TimeSpan.FromMinutes(2);

    /// <summary>O PawnIO precisa do Windows 10 1809 ou mais novo, de 64 bits.</summary>
    public static bool IsSupported => Environment.Is64BitOperatingSystem
        && int.TryParse(Read(WindowsKey, "CurrentBuildNumber"), NumberStyles.None, CultureInfo.InvariantCulture, out var build)
        && build >= OldestBuild;

    /// <summary>Está neste PC, posto pelo Clarion ou por outro programa.</summary>
    public static bool IsInstalled => Read(UninstallKey, "DisplayVersion") is { Length: > 0 };

    /// <summary>Foi o Clarion que instalou. O que outro programa pôs não é nosso para remover.</summary>
    public static bool IsOurs => IsInstalled && Read(ClarionKey, OwnerValue) == Ours;

    /// <summary>A pessoa removeu pelo Clarion: uma atualização não põe de volta sem ela marcar.</summary>
    public static bool WasRemoved => !IsInstalled && Read(ClarionKey, OwnerValue) == Removed;

    /// <summary>Instala sem abrir janela. Precisa de administrador e pode demorar: nunca na tela.</summary>
    /// <param name="folder">A pasta do Clarion, onde está o instalador do driver.</param>
    public static DriverOutcome Install(string folder)
    {
        if (IsInstalled)
        {
            return DriverOutcome.Done;
        }

        var setup = Path.Combine(folder, SetupName);
        if (!File.Exists(setup))
        {
            return DriverOutcome.Missing;
        }

        try
        {
            // Aberto só para leitura até terminar: ninguém troca o arquivo entre a conferência e a abertura.
            using var file = new FileStream(setup, FileMode.Open, FileAccess.Read, FileShare.Read);
            return Fingerprint(file) == SetupSha256 ? Finish(Run(setup, "-install -silent"), installed: true) : DriverOutcome.Failed;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return DriverOutcome.Failed;
        }
    }

    /// <summary>Remove o driver que o Clarion instalou. Precisa de administrador e pode demorar.</summary>
    public static DriverOutcome Uninstall()
    {
        if (!IsOurs)
        {
            return DriverOutcome.Done;
        }

        var uninstaller = Path.Combine(Read(UninstallKey, "InstallLocation") ?? string.Empty, "uninstall.exe");
        return File.Exists(uninstaller) ? Finish(Run(uninstaller, "-uninstall -silent"), installed: false) : DriverOutcome.Missing;
    }

    private static DriverOutcome Finish(int? exitCode, bool installed)
    {
        // Vale o que o Windows mostra, e não só o que o instalador respondeu.
        if (exitCode is not (0 or RestartRequired) || (IsInstalled != installed && exitCode != RestartRequired))
        {
            return DriverOutcome.Failed;
        }

        using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        using (var key = root.CreateSubKey(ClarionKey))
        {
            key.SetValue(OwnerValue, installed ? Ours : Removed);
        }

        return exitCode == RestartRequired ? DriverOutcome.NeedsRestart : DriverOutcome.Done;
    }

    private static int? Run(string program, string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = false, CreateNoWindow = true });
            return process is not null && process.WaitForExit((int)s_patience.TotalMilliseconds) ? process.ExitCode : null;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    private static string Fingerprint(Stream file)
    {
#pragma warning disable CA1850 // O instalador usa o .NET Framework, que não tem SHA256.HashData.
        using var sha = SHA256.Create();
        return string.Concat(sha.ComputeHash(file).Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
#pragma warning restore CA1850
    }

    private static string? Read(string path, string name)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = root.OpenSubKey(path);
        return key?.GetValue(name) as string;
    }
}
