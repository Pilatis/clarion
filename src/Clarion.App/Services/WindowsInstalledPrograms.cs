using Clarion.Core.Programs;
using Microsoft.Win32;

namespace Clarion.App.Services;

/// <summary>Lê "Aplicativos instalados" das mesmas chaves do Registro que o Painel de Controle usa.</summary>
public sealed class WindowsInstalledPrograms : IInstalledPrograms
{
    private const string UninstallPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    public IReadOnlyList<UninstallKey> ReadKeys()
    {
        var list = new List<UninstallKey>();
        Read(list, RegistryHive.CurrentUser, RegistryView.Default, ProgramScope.User);
        Read(list, RegistryHive.LocalMachine, RegistryView.Registry64, ProgramScope.Machine);
        Read(list, RegistryHive.LocalMachine, RegistryView.Registry32, ProgramScope.Machine32);
        return list;
    }

    public bool StillInstalled(InstalledProgram program)
    {
        ArgumentNullException.ThrowIfNull(program);
        try
        {
            using var root = Open(program.Scope);
            using var key = root.OpenSubKey($@"{UninstallPath}\{program.KeyName}");
            return key?.GetValue("UninstallString") is not null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return true;
        }
    }

    private static RegistryKey Open(ProgramScope scope) => scope switch
    {
        ProgramScope.User => RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default),
        ProgramScope.Machine => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64),
        _ => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32),
    };

    private static void Read(List<UninstallKey> list, RegistryHive hive, RegistryView view, ProgramScope scope)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = root.OpenSubKey(UninstallPath);
            if (uninstall is null)
            {
                return;
            }

            foreach (var name in uninstall.GetSubKeyNames())
            {
                try
                {
                    using var key = uninstall.OpenSubKey(name);
                    if (key is null)
                    {
                        continue;
                    }

                    var values = key.GetValueNames()
                        .Where(v => v.Length > 0)
                        .ToDictionary(v => v, v => key.GetValue(v), StringComparer.OrdinalIgnoreCase);
                    list.Add(new UninstallKey(name, scope, values));
                }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
                {
                    // Chave sem permissão de leitura: pula.
                }
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // Sem acesso ao ramo inteiro: segue com os outros.
        }
    }
}
