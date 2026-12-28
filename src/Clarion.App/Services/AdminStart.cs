using System.ComponentModel;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using Clarion.Core.Platform;

namespace Clarion.App.Services;

/// <summary>
/// Faz o Clarion abrir sempre como administrador. Quando alguém abre o atalho sem permissão:
/// 1. se o Clarion já está aberto, só traz a janela para a frente;
/// 2. se existe a tarefa "abrir como administrador" e ela aponta para este mesmo Clarion,
///    inicia a tarefa (o Windows não pergunta);
/// 3. se não, pede a permissão do Windows uma vez (UAC).
/// Se a pessoa recusar, o Clarion abre normal e as funções que precisam de administrador
/// continuam com o botão "Reiniciar como administrador".
/// </summary>
public static class AdminStart
{
    /// <summary>Retorna true quando outra cópia (elevada) assumiu e esta deve fechar.</summary>
    public static bool TryHandOff(string[] args, string instanceName, string activateEventName)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (new WindowsElevation().IsAdministrator || args.Contains(AdminLaunch.NoElevateArgument) || Environment.ProcessPath is not { } exe)
        {
            return false;
        }

        var minimized = args.Contains(AdminLaunch.MinimizedArgument);

        // 1. Já aberto (normalmente como administrador): só mostra a janela. No início com o
        //    Windows, não mostra nada: o Clarion já está na bandeja.
        if (InstanceExists(instanceName))
        {
            if (!minimized)
            {
                Activate(activateEventName);
            }

            return true;
        }

        // 2. Tarefa do Agendador: sem pergunta. Só vale se ela abre exatamente este .exe.
        //    Aberto pelo início com o Windows, usa a tarefa que abre direto na bandeja.
        var task = minimized ? AdminLaunch.LogonTaskName : AdminLaunch.OpenTaskName;
        if (AdminLaunch.PointsTo(TaskScheduler.ReadXml(task), exe) && TaskScheduler.Run(task))
        {
            return true;
        }

        // 3. Pergunta do Windows.
        try
        {
            Process.Start(new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = string.Join(' ', args.Select(a => a.Contains(' ', StringComparison.Ordinal) ? $"\"{a}\"" : a)),
            })?.Dispose();
            return true;
        }
        catch (Win32Exception)
        {
            return false; // recusou: abre sem administrador
        }
    }

    /// <summary>
    /// Segurança dos objetos de "uma instância só": o usuário (mesmo sem administrador) pode
    /// abrir e sinalizar, para que o atalho comum consiga trazer a janela do Clarion elevado.
    /// </summary>
    public static MutexSecurity MutexAccess()
    {
        var security = new MutexSecurity();
        security.AddAccessRule(new MutexAccessRule(CurrentUser(), MutexRights.Synchronize | MutexRights.Modify, AccessControlType.Allow));
        security.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), MutexRights.FullControl, AccessControlType.Allow));
        return security;
    }

    public static EventWaitHandleSecurity EventAccess()
    {
        var security = new EventWaitHandleSecurity();
        security.AddAccessRule(new EventWaitHandleAccessRule(CurrentUser(), EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify, AccessControlType.Allow));
        security.AddAccessRule(new EventWaitHandleAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), EventWaitHandleRights.FullControl, AccessControlType.Allow));
        return security;
    }

    private static SecurityIdentifier CurrentUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User!;
    }

    private static bool InstanceExists(string name)
    {
        try
        {
            if (Mutex.TryOpenExisting(name, out var existing))
            {
                existing.Dispose();
                return true;
            }

            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true; // existe, só não deu para abrir: é de uma cópia elevada antiga
        }
    }

    private static void Activate(string name)
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(name, out var handle))
            {
                handle.Set();
                handle.Dispose();
            }
        }
        catch (UnauthorizedAccessException)
        {
            // Cópia antiga sem permissão para o usuário: fica como está.
        }
    }
}
