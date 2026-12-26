using System.Runtime.InteropServices;

namespace Clarion.App.Services;

/// <summary>
/// Acesso mínimo ao Agendador de Tarefas do Windows (Task Scheduler 2.0, pela interface COM
/// "Schedule.Service"). O XML vai direto para o Windows, sem arquivo temporário no meio, para
/// que nenhum outro programa consiga trocar o conteúdo antes de ele ser registrado.
/// </summary>
public static class TaskScheduler
{
    private const int CreateOrUpdate = 6;
    private const int LogonInteractiveToken = 3;

    /// <summary>Cria ou atualiza uma tarefa na pasta raiz. Precisa de administrador.</summary>
    public static bool Register(string name, string xml)
    {
        try
        {
            var root = Connect()?.GetFolder("\\");
            if (root is null)
            {
                return false;
            }

            root.RegisterTask(name, xml, CreateOrUpdate, null, null, LogonInteractiveToken, null);
            return true;
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException or ArgumentException or InvalidCastException
                                          or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return false;
        }
    }

    public static void Delete(string name)
    {
        try
        {
            Connect()?.GetFolder("\\").DeleteTask(name, 0);
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException or ArgumentException or InvalidCastException
                                          or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            // Não existia (ou não deu): nada a fazer.
        }
    }

    /// <summary>XML de uma tarefa, ou null se ela não existe.</summary>
    public static string? ReadXml(string name)
    {
        try
        {
            return Connect()?.GetFolder("\\").GetTask(name).Xml as string;
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException or ArgumentException or InvalidCastException
                                          or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return null;
        }
    }

    /// <summary>Inicia uma tarefa agora. Funciona sem administrador se a tarefa for do usuário.</summary>
    public static bool Run(string name)
    {
        try
        {
            var task = Connect()?.GetFolder("\\").GetTask(name);
            if (task is null)
            {
                return false;
            }

            task.Run(null);
            return true;
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException or ArgumentException or InvalidCastException
                                          or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return false;
        }
    }

    private static dynamic? Connect()
    {
        if (Type.GetTypeFromProgID("Schedule.Service") is not { } type || Activator.CreateInstance(type) is not { } service)
        {
            return null;
        }

        dynamic scheduler = service;
        scheduler.Connect();
        return scheduler;
    }
}
