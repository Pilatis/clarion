namespace Limpador.Core.Memory;

/// <summary>O que a limpeza de memória deve liberar.</summary>
[Flags]
public enum MemoryCleanTargets
{
    None = 0,

    /// <summary>Reduz a memória de trabalho dos programas abertos. Não precisa de administrador.</summary>
    WorkingSets = 1,

    /// <summary>Esvazia a lista em espera (arquivos já usados guardados na RAM). Precisa de administrador.</summary>
    StandbyList = 2,

    /// <summary>Reduz o cache de arquivos do sistema. Precisa de administrador.</summary>
    SystemFileCache = 4,

    All = WorkingSets | StandbyList | SystemFileCache,
}
