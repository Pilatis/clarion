using System.IO;
using System.Security;
using Limpador.Core.Startup;
using Microsoft.Win32;

namespace Limpador.App.Services;

/// <summary>
/// Programas de inicialização do Registro e das pastas Inicializar. Ligar e desligar usa as
/// chaves "StartupApproved", como o Gerenciador de Tarefas: nada é apagado, e dá para
/// voltar atrás por aqui ou pelo próprio Windows.
/// </summary>
public sealed class WindowsStartupPrograms(TimeProvider time) : IStartupPrograms
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32Key = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedRoot = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public IReadOnlyList<StartupEntry> List()
    {
        var list = new List<StartupEntry>();
        ReadRegistry(list, Registry.CurrentUser, RunKey, StartupSource.UserRegistry);
        ReadRegistry(list, Registry.LocalMachine, RunKey, StartupSource.MachineRegistry);
        ReadRegistry(list, Registry.LocalMachine, Run32Key, StartupSource.MachineRegistry32);
        ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), StartupSource.UserFolder);
        ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), StartupSource.CommonFolder);
        return list;
    }

    public bool SetEnabled(StartupEntry entry, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var (hive, subKey) = ApprovalKey(entry.Source);
        try
        {
            using var key = hive.CreateSubKey(subKey, writable: true);
            key.SetValue(ValueName(entry), StartupApproval.Create(enabled, time.GetUtcNow().UtcDateTime), RegistryValueKind.Binary);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            return false;
        }
    }

    private static void ReadRegistry(List<StartupEntry> list, RegistryKey hive, string path, StartupSource source)
    {
        try
        {
            using var key = hive.OpenSubKey(path);
            if (key is null)
            {
                return;
            }

            var (approvalHive, approvalPath) = ApprovalKey(source);
            using var approved = approvalHive.OpenSubKey(approvalPath);
            foreach (var name in key.GetValueNames().Where(n => !string.IsNullOrEmpty(n)))
            {
                var command = key.GetValue(name)?.ToString() ?? string.Empty;
                var enabled = StartupApproval.IsEnabled(approved?.GetValue(name) as byte[]);
                list.Add(new StartupEntry(name, command, CommandLine.ExtractExecutable(command), source, enabled));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            // Sem permissão para ler esta chave: segue com o resto.
        }
    }

    private static void ReadFolder(List<StartupEntry> list, string folder, StartupSource source)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            return;
        }

        try
        {
            var (approvalHive, approvalPath) = ApprovalKey(source);
            using var approved = approvalHive.OpenSubKey(approvalPath);
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var fileName = Path.GetFileName(file);
                if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var enabled = StartupApproval.IsEnabled(approved?.GetValue(fileName) as byte[]);
                list.Add(new StartupEntry(Path.GetFileNameWithoutExtension(file), file, file, source, enabled));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            // Pasta sem permissão.
        }
    }

    private static (RegistryKey Hive, string Path) ApprovalKey(StartupSource source) => source switch
    {
        StartupSource.UserRegistry => (Registry.CurrentUser, ApprovedRoot + "Run"),
        StartupSource.MachineRegistry => (Registry.LocalMachine, ApprovedRoot + "Run"),
        StartupSource.MachineRegistry32 => (Registry.LocalMachine, ApprovedRoot + "Run32"),
        StartupSource.UserFolder => (Registry.CurrentUser, ApprovedRoot + "StartupFolder"),
        _ => (Registry.LocalMachine, ApprovedRoot + "StartupFolder"),
    };

    // Nas pastas, o Windows usa o nome do arquivo com extensão (ex.: "OneNote.lnk").
    private static string ValueName(StartupEntry entry) =>
        entry.Source is StartupSource.UserFolder or StartupSource.CommonFolder ? Path.GetFileName(entry.Command) : entry.Name;
}
