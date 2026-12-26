using System.Security.Principal;
using Clarion.Core.Platform;
using Microsoft.Win32;

namespace Clarion.App.Services;

/// <summary>
/// Liga ou desliga o início junto com o Windows e a abertura sem pergunta do Windows.
///
/// Como o Clarion roda como administrador, a chave Run do registro não serve: o Windows não
/// abre programas elevados por ela. No lugar, usamos tarefas do Agendador. Elas só são criadas
/// quando o Clarion está em Arquivos de Programas (pasta que só administradores alteram); fora
/// dela, volta para a chave Run, e o Windows pergunta ao abrir.
/// </summary>
public sealed class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Clarion";
    private const string LegacyValueName = "Limpador";

    private static readonly string[] s_protectedRoots =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
    ];

    private readonly bool _elevated = new WindowsElevation().IsAdministrator;

    /// <summary>Este Clarion está numa pasta segura para dispensar a pergunta do Windows.</summary>
    public static bool IsProtectedInstall =>
        Environment.ProcessPath is { } path && AdminLaunch.IsProtectedLocation(path, s_protectedRoots);

    /// <summary>Dá para abrir sem a pergunta do Windows (instalação segura e app já elevado).</summary>
    public bool CanSkipPrompt => _elevated && IsProtectedInstall;

    public void SetEnabled(bool enabled)
    {
        using (var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
        {
            // Nome antigo do app: some para não abrir duas vezes.
            key?.DeleteValue(LegacyValueName, throwOnMissingValue: false);
        }

        if (CanSkipPrompt && Environment.ProcessPath is { } exe)
        {
            SetRunValue(null);
            if (enabled)
            {
                TaskScheduler.Register(AdminLaunch.LogonTaskName, AdminLaunch.TaskXml(exe, AdminLaunch.MinimizedArgument, CurrentUser(), atLogon: true));
            }
            else
            {
                TaskScheduler.Delete(AdminLaunch.LogonTaskName);
            }

            return;
        }

        if (_elevated)
        {
            TaskScheduler.Delete(AdminLaunch.LogonTaskName);
        }

        SetRunValue(enabled && Environment.ProcessPath is { } path ? $"\"{path}\" {AdminLaunch.MinimizedArgument}" : null);
    }

    /// <summary>
    /// Liga ou desliga a tarefa que abre o Clarion como administrador sem perguntar. Fica
    /// desligada (e a pergunta volta) se a instalação não estiver em Arquivos de Programas.
    /// </summary>
    public void SetOpenWithoutPrompt(bool enabled)
    {
        if (!_elevated)
        {
            return;
        }

        if (enabled && CanSkipPrompt && Environment.ProcessPath is { } exe)
        {
            TaskScheduler.Register(AdminLaunch.OpenTaskName, AdminLaunch.TaskXml(exe, string.Empty, CurrentUser(), atLogon: false));
        }
        else
        {
            TaskScheduler.Delete(AdminLaunch.OpenTaskName);
        }
    }

    private static void SetRunValue(string? command)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key is null)
        {
            return;
        }

        if (command is null)
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        else
        {
            key.SetValue(ValueName, command);
        }
    }

    private static string CurrentUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value ?? identity.Name;
    }
}
