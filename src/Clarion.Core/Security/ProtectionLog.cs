namespace Clarion.Core.Security;

/// <summary>Algo que a proteção fez, para o histórico.</summary>
public sealed record ProtectionEvent(DateTimeOffset When, string Title, string Detail, bool IsProblem = false);

/// <summary>O histórico guardado nas preferências, do mais novo para o mais velho e com tamanho limitado.</summary>
public static class ProtectionLog
{
    public const int Limit = 40;

    public static IReadOnlyList<ProtectionEvent> Add(IReadOnlyList<ProtectionEvent> log, ProtectionEvent entry)
    {
        ArgumentNullException.ThrowIfNull(log);
        return [entry, .. log.Take(Limit - 1)];
    }
}
