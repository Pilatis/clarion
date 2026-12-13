namespace Limpador.Core.Startup;

/// <summary>De onde o Windows tira o programa que abre na inicialização.</summary>
public enum StartupSource
{
    /// <summary>Registro do usuário (HKCU\...\Run).</summary>
    UserRegistry,

    /// <summary>Registro de todos os usuários (HKLM\...\Run). Mudar pede administrador.</summary>
    MachineRegistry,

    /// <summary>Registro de todos os usuários, programas de 32 bits (WOW6432Node).</summary>
    MachineRegistry32,

    /// <summary>Pasta Inicializar do usuário.</summary>
    UserFolder,

    /// <summary>Pasta Inicializar de todos os usuários. Mudar pede administrador.</summary>
    CommonFolder,
}

/// <summary>Um programa que abre junto com o Windows.</summary>
public sealed record StartupEntry(
    string Name,
    string Command,
    string? ExecutablePath,
    StartupSource Source,
    bool IsEnabled)
{
    /// <summary>Entradas de todos os usuários só mudam com permissão de administrador.</summary>
    public bool NeedsAdministrator => Source is StartupSource.MachineRegistry or StartupSource.MachineRegistry32 or StartupSource.CommonFolder;

    public string SourceText => Source switch
    {
        StartupSource.UserRegistry => "Registro do usuário",
        StartupSource.MachineRegistry or StartupSource.MachineRegistry32 => "Registro de todos os usuários",
        StartupSource.UserFolder => "Pasta Inicializar",
        _ => "Pasta Inicializar de todos",
    };
}

/// <summary>Lê e liga/desliga os programas de inicialização.</summary>
public interface IStartupPrograms
{
    IReadOnlyList<StartupEntry> List();

    /// <summary>Liga ou desliga do mesmo jeito que o Gerenciador de Tarefas (o programa não é removido).</summary>
    bool SetEnabled(StartupEntry entry, bool enabled);
}
