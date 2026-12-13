namespace Limpador.Core.IO;

/// <summary>Resultado da tentativa de apagar um arquivo.</summary>
public enum DeleteOutcome
{
    Deleted,
    NotFound,
    InUse,
    AccessDenied,
    Failed,
}
