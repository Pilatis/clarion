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
    public static bool Register(string name, string xml) => Try(() =>
    {
        var root = Connect()?.GetFolder("\\");
        if (root is null)
        {
            return false;
        }

        root.RegisterTask(name, xml, CreateOrUpdate, null, null, LogonInteractiveToken, null);
        return true;
    });

    /// <summary>Apaga uma tarefa. Se ela não existe, não faz nada.</summary>
    public static void Delete(string name) => Try(() =>
    {
        Connect()?.GetFolder("\\").DeleteTask(name, 0);
        return true;
    });

    /// <summary>XML de uma tarefa, ou null se ela não existe.</summary>
    public static string? ReadXml(string name) => Try(() => Connect()?.GetFolder("\\").GetTask(name).Xml as string);

    /// <summary>Inicia uma tarefa agora. Funciona sem administrador se a tarefa for do usuário.</summary>
    public static bool Run(string name) => Try(() =>
    {
        var task = Connect()?.GetFolder("\\").GetTask(name);
        if (task is null)
        {
            return false;
        }

        task.Run(null);
        return true;
    });

    /// <summary>
    /// O .NET transforma cada código de erro do Agendador numa exceção diferente: "a tarefa não
    /// existe", por exemplo, chega como FileNotFoundException, e não como COMException. Como o
    /// Agendador é só um extra, qualquer falha aqui vira "não deu".
    /// </summary>
    private static T? Try<T>(Func<T?> action)
    {
        try
        {
            return action();
        }
        catch (Exception)
        {
            return default;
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
