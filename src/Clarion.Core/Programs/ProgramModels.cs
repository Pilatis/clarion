namespace Clarion.Core.Programs;

/// <summary>Onde o programa se registrou no Windows.</summary>
public enum ProgramScope
{
    /// <summary>Só para o usuário atual (HKCU).</summary>
    User,

    /// <summary>Para todos os usuários (HKLM). Desinstalar costuma pedir administrador.</summary>
    Machine,

    /// <summary>Para todos os usuários, programa de 32 bits (WOW6432Node).</summary>
    Machine32,
}

/// <summary>Uma chave crua de "Desinstalar ou alterar um programa", do jeito que veio do Registro.</summary>
public sealed record UninstallKey(string KeyName, ProgramScope Scope, IReadOnlyDictionary<string, object?> Values);

/// <summary>Um programa instalado que dá para desinstalar.</summary>
public sealed record InstalledProgram(
    string KeyName,
    ProgramScope Scope,
    string Name,
    string? Publisher,
    string? Version,
    DateOnly? InstallDate,
    long? SizeBytes,
    string? InstallLocation,
    string? IconPath,
    string UninstallCommand,
    bool IsWindowsInstaller)
{
    /// <summary>Identifica o programa mesmo se dois tiverem o mesmo nome.</summary>
    public string Id => $"{Scope}:{KeyName}";

    public bool NeedsAdministrator => Scope is not ProgramScope.User;
}

/// <summary>Uma pasta que ficou para trás depois da desinstalação.</summary>
public sealed record Leftover(string Path, long SizeBytes, string Reason);

/// <summary>Lê os programas instalados e confere se um ainda está lá.</summary>
public interface IInstalledPrograms
{
    IReadOnlyList<UninstallKey> ReadKeys();

    /// <summary>A chave do programa ainda existe no Registro?</summary>
    bool StillInstalled(InstalledProgram program);
}
