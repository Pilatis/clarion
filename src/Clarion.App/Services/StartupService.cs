using System.Security.Principal;
using Clarion.Core.Platform;
using Clarion.Core.Startup;
using Microsoft.Win32;

namespace Clarion.App.Services;

/// <summary>
/// Liga ou desliga o início junto com o Windows e a abertura sem pergunta do Windows.
///
/// O início fica na chave Run do registro, como nos outros programas: assim o Clarion aparece em
/// "Aplicativos de inicialização" do Windows e do Gerenciador de Tarefas, com o nome e a logo.
/// O Windows não abre programas elevados pela chave Run, então ela abre o Clarion comum, que
/// passa a vez para a tarefa "Clarion - iniciar com o Windows" do Agendador (com administrador,
/// sem pergunta). A tarefa só é criada com o Clarion em Arquivos de Programas (pasta que só
/// administradores alteram); fora dela, o Windows pergunta ao abrir.
/// </summary>
public sealed class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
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

    /// <summary>
    /// A pessoa desligou o Clarion em "Aplicativos de inicialização" do Windows ou no Gerenciador
    /// de Tarefas. Nesse caso o Clarion respeita e não liga de novo sozinho.
    /// </summary>
    public static bool IsDisabledByWindows()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey);
        if (run?.GetValue(ValueName) is null)
        {
            return false;
        }

        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
        return !StartupApproval.IsEnabled(approved?.GetValue(ValueName) as byte[]);
    }

    public void SetEnabled(bool enabled)
    {
        using (var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
        {
            // Nome antigo do app: some para não abrir duas vezes.
            key?.DeleteValue(LegacyValueName, throwOnMissingValue: false);
        }

        var exe = Environment.ProcessPath;
        if (!enabled || exe is null)
        {
            SetRunValue(null);
            if (_elevated)
            {
                TaskScheduler.Delete(AdminLaunch.LogonTaskName);
            }

            return;
        }

        SetRunValue($"\"{exe}\" {AdminLaunch.MinimizedArgument}");
        MarkApproved();
        if (CanSkipPrompt)
        {
            // Sem gatilho próprio: quem a chama é o Clarion aberto pela chave Run.
            TaskScheduler.Register(AdminLaunch.LogonTaskName, AdminLaunch.TaskXml(exe, AdminLaunch.MinimizedArgument, CurrentUser(), atLogon: false));
        }
        else if (_elevated)
        {
            TaskScheduler.Delete(AdminLaunch.LogonTaskName);
        }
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

    /// <summary>Ligar pelo Clarion também liga na lista de inicialização do Windows.</summary>
    private static void MarkApproved()
    {
        using var key = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
        if (key?.GetValue(ValueName) is byte[] value && !StartupApproval.IsEnabled(value))
        {
            key.SetValue(ValueName, StartupApproval.Create(enabled: true, DateTime.UtcNow), RegistryValueKind.Binary);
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
