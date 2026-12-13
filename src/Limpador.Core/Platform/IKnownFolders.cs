namespace Limpador.Core.Platform;

/// <summary>Pastas conhecidas do Windows usadas pelo catálogo de limpeza.</summary>
public interface IKnownFolders
{
    string UserTemp { get; }

    string LocalAppData { get; }

    string RoamingAppData { get; }

    string ProgramData { get; }

    string WindowsDirectory { get; }

    /// <summary>Pastas que nunca podem ser raiz de uma limpeza.</summary>
    IReadOnlyList<string> ProtectedFolders { get; }
}
