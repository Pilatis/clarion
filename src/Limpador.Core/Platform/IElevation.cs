namespace Limpador.Core.Platform;

/// <summary>Informa se o app está rodando como administrador.</summary>
public interface IElevation
{
    bool IsAdministrator { get; }
}
