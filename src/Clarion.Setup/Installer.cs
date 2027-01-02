using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using Clarion.Core.IO;
using Clarion.Core.Platform;
using Microsoft.Win32;

namespace Clarion.Setup;

/// <summary>
/// Instala e remove o Clarion: arquivos em Arquivos de Programas\Clarion (pasta que só
/// administradores alteram, porque o Clarion roda como administrador), atalhos e a entrada em
/// "Aplicativos instalados". Versões antigas ficavam em %LocalAppData%\Programs\Clarion e são
/// levadas para o lugar novo na atualização.
/// </summary>
public static class Installer
{
    public const string AppName = "Clarion";
    public const string Publisher = "Pilatis";
    public const string ExeName = "Clarion.exe";
    public const string UninstallerName = "Desinstalar Clarion.exe";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Clarion";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Tarefas do Agendador criadas pelo Clarion (abrir como administrador sem perguntar).</summary>
    private static readonly string[] s_tasks = ["Clarion - abrir como administrador", "Clarion - iniciar com o Windows"];

    public static string DefaultFolder =>
        Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") is { Length: > 0 } x64
            ? x64
            : Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName);

    /// <summary>Onde as versões antigas eram instaladas (pasta do usuário).</summary>
    public static string LegacyFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);

    public static string DataFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);

    public static string Version =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.1.0";

    /// <summary>true quando este arquivo traz o app dentro (instalador); false no desinstalador.</summary>
    public static bool HasPayload => Assembly.GetExecutingAssembly().GetManifestResourceInfo("payload.zip") is not null;

    public static bool IsInstalled =>
        File.Exists(Path.Combine(InstalledFolder ?? DefaultFolder, ExeName)) || File.Exists(Path.Combine(DefaultFolder, ExeName))
        || File.Exists(Path.Combine(LegacyFolder, ExeName));

    public static string? InstalledFolder
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
            return key?.GetValue("InstallLocation") as string;
        }
    }

    public static Process[] RunningApp() => Process.GetProcessesByName(AppName);

    public static void CloseRunningApp()
    {
        foreach (var process in RunningApp())
        {
            using (process)
            {
                try
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // Já fechou.
                }
            }
        }
    }

    /// <param name="heatDriver">Instalar também o PawnIO, que lê a temperatura do processador.</param>
    /// <returns>Como ficou o driver. Sem ele o Clarion funciona do mesmo jeito, então nunca é erro.</returns>
    public static DriverOutcome Install(string folder, bool desktopShortcut, bool heatDriver, IProgress<(double Fraction, string Text)> progress)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var previous = InstalledFolder;

        // Tudo é preparado ao lado e só depois trocado: se faltar espaço ou um arquivo estiver em
        // uso, a versão que já funcionava continua no lugar.
        var staging = FolderSwap.StagingFor(folder);
        FolderSwap.Remove(staging);
        try
        {
            Extract(assembly, staging, progress);
        }
        catch
        {
            FolderSwap.Remove(staging);
            throw;
        }

        // Só tira o que já estava se a pasta for mesmo do Clarion, para nunca limpar uma pasta errada.
        progress.Report((0.91, "Trocando os arquivos..."));
        FolderSwap.Replace(staging, folder, removeOld: File.Exists(Path.Combine(folder, ExeName)));

        progress.Report((0.92, "Criando atalhos..."));
        var exe = Path.Combine(folder, ExeName);
        CreateShortcut(StartMenuShortcut, exe, "Limpeza de disco e memória");
        if (desktopShortcut)
        {
            CreateShortcut(DesktopShortcut, exe, "Limpeza de disco e memória");
        }

        progress.Report((0.97, "Registrando no Windows..."));
        using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            key.SetValue("DisplayName", AppName);
            key.SetValue("DisplayVersion", Version);
            key.SetValue("Publisher", Publisher);
            key.SetValue("DisplayIcon", exe);
            key.SetValue("InstallLocation", folder);
            key.SetValue("UninstallString", $"\"{Path.Combine(folder, UninstallerName)}\"");
            key.SetValue("URLInfoAbout", "https://github.com/Pilatis/clarion");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("EstimatedSize", (int)(FolderSize(folder) / 1024), RegistryValueKind.DWord);
        }

        // Versão antiga na pasta do usuário: sai, para não ficarem dois Clarion. Só apaga se a
        // pasta tiver mesmo o Clarion.exe.
        foreach (var old in new[] { previous, LegacyFolder }.Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!SameFolder(old!, folder) && File.Exists(Path.Combine(old!, ExeName)))
            {
                progress.Report((0.99, "Removendo a instalação antiga..."));
                ClearFolder(old!);
                TryDeleteDirectory(old!);
            }
        }

        // A entrada antiga de iniciar com o Windows não abre app de administrador; o Clarion
        // cria a tarefa nova sozinho na primeira abertura.
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
        {
            run?.DeleteValue(AppName, throwOnMissingValue: false);
        }

        var driver = DriverOutcome.Done;
        if (heatDriver)
        {
            progress.Report((0.99, "Instalando o driver da temperatura..."));
            driver = PawnIoDriver.Install(folder);
        }

        progress.Report((1, "Pronto"));
        return driver;
    }

    private static void Extract(Assembly assembly, string folder, IProgress<(double Fraction, string Text)> progress)
    {
        using (var stream = assembly.GetManifestResourceStream("payload.zip")!)
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            var total = zip.Entries.Sum(e => e.Length);
            NeedSpace(folder, total);
            long done = 0;
            var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
            foreach (var entry in zip.Entries)
            {
                var target = Path.GetFullPath(Path.Combine(folder, entry.FullName));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    continue; // nunca escreve fora da pasta escolhida
                }

                if (entry.FullName.EndsWith("/", StringComparison.Ordinal))
                {
                    Directory.CreateDirectory(target);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, overwrite: true);
                done += entry.Length;
                progress.Report((0.02 + (0.88 * done / Math.Max(1, total)), $"Copiando {entry.Name}"));
            }
        }

        using var uninstaller = assembly.GetManifestResourceStream("uninstall.exe");
        if (uninstaller is not null)
        {
            using var file = File.Create(Path.Combine(folder, UninstallerName));
            uninstaller.CopyTo(file);
        }
    }

    /// <summary>Avisa antes de começar, em vez de parar no meio com o disco cheio.</summary>
    private static void NeedSpace(string folder, long bytes)
    {
        const long slack = 50L * 1024 * 1024;
        var root = Path.GetPathRoot(Path.GetFullPath(folder));
        if (root is null || root.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return; // pasta de rede: o Windows não diz por aqui quanto tem livre
        }

        var free = new DriveInfo(root).AvailableFreeSpace;
        if (free < bytes + slack)
        {
            throw new IOException($"Faltam {(bytes + slack - free) / (1024 * 1024) + 1} MB livres no disco {root.TrimEnd('\\')}. Libere espaço e tente de novo.");
        }
    }

    private static bool SameFolder(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    public static void Uninstall(string folder, bool removeData, bool removeDriver, IProgress<(double Fraction, string Text)> progress)
    {
        progress.Report((0.1, "Removendo atalhos..."));
        TryDelete(StartMenuShortcut);
        TryDelete(DesktopShortcut);

        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
        {
            run?.DeleteValue(AppName, throwOnMissingValue: false);
        }

        foreach (var task in s_tasks)
        {
            DeleteTask(task);
        }

        progress.Report((0.2, "Devolvendo os ajustes da rede..."));
        RestoreNetwork(folder);

        progress.Report((0.3, "Apagando os arquivos do app..."));
        if (File.Exists(Path.Combine(folder, ExeName)))
        {
            ClearFolder(folder);
            TryDeleteDirectory(folder);
        }

        if (removeDriver)
        {
            progress.Report((0.7, "Removendo o driver da temperatura..."));
            PawnIoDriver.Uninstall();
        }

        if (removeData)
        {
            progress.Report((0.8, "Apagando preferências e histórico..."));
            TryDeleteDirectory(DataFolder);
            TryDeleteDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName));
        }

        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
        progress.Report((1, "Pronto"));
    }

    public static void Launch(string folder) =>
        Process.Start(new ProcessStartInfo(Path.Combine(folder, ExeName)) { UseShellExecute = true })?.Dispose();

    /// <summary>O próprio Clarion desfaz os ajustes da página Conexão antes de sair do PC.</summary>
    private static void RestoreNetwork(string folder)
    {
        var app = Path.Combine(folder, ExeName);
        if (File.Exists(app))
        {
            RunHidden(app, "--desfazer-rede", 120000);
        }

        // Mesmo sem o app, ninguém fica sem internet por causa dele.
        RunHidden(InSystem("netsh.exe"), "advfirewall firewall delete rule name=\"Clarion - internet pausada\"", 10000);
    }

    private static void DeleteTask(string name) => RunHidden(InSystem("schtasks.exe"), $"/delete /tn \"{name}\" /f", 10000);

    private static string InSystem(string program) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), program);

    private static void RunHidden(string program, string arguments, int limit)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            process?.WaitForExit(limit);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Não abriu: a remoção continua.
        }
    }

    private static string StartMenuShortcut =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");

    /// <summary>Já existe atalho na Área de Trabalho (a atualização mantém como estava).</summary>
    public static bool HasDesktopShortcut => File.Exists(DesktopShortcut);

    /// <summary>Espera o Clarion fechar sozinho (ele fecha ao abrir a atualização); se não fechar, fecha.</summary>
    public static void WaitForAppToClose(TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (RunningApp().Length > 0 && DateTime.UtcNow < until)
        {
            Thread.Sleep(300);
        }

        if (RunningApp().Length > 0)
        {
            CloseRunningApp();
        }
    }

    private static string DesktopShortcut =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");

    private static void ClearFolder(string folder)
    {
        var self = Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            if (!string.Equals(Path.GetFullPath(file), self, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(file);
            }
        }

        foreach (var dir in Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
        {
            TryDeleteDirectory(dir);
        }
    }

    private static long FolderSize(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Arquivo em uso: fica para trás, sem travar o resto.
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Pasta em uso.
        }
    }

    /// <summary>Cria um atalho .lnk usando a interface IShellLink do Windows.</summary>
    private static void CreateShortcut(string path, string target, string description)
    {
        var link = (IShellLinkW)new ShellLink();
        link.SetPath(target);
        link.SetWorkingDirectory(Path.GetDirectoryName(target)!);
        link.SetDescription(description);
        link.SetIconLocation(target, 0);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        ((IPersistFile)link).Save(path, true);
        Marshal.FinalReleaseComObject(link);
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder file, int maxPath, IntPtr findData, int flags);

        void GetIDList(out IntPtr idList);

        void SetIDList(IntPtr idList);

        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder name, int maxName);

        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);

        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder dir, int maxPath);

        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);

        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder args, int maxPath);

        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);

        void GetHotkey(out short hotkey);

        void SetHotkey(short hotkey);

        void GetShowCmd(out int showCmd);

        void SetShowCmd(int showCmd);

        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder iconPath, int maxPath, out int iconIndex);

        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex);

        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string relativePath, int reserved);

        void Resolve(IntPtr hwnd, int flags);

        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid classId);

        [PreserveSig]
        int IsDirty();

        void Load([MarshalAs(UnmanagedType.LPWStr)] string fileName, int mode);

        void Save([MarshalAs(UnmanagedType.LPWStr)] string fileName, [MarshalAs(UnmanagedType.Bool)] bool remember);

        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string fileName);

        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string fileName);
    }
}
