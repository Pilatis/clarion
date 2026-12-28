namespace Clarion.Core.Hardware;

/// <summary>Problemas de peça que o Windows anota no registro do sistema.</summary>
public enum SignalKind
{
    /// <summary>O PC desligou ou reiniciou sem se despedir.</summary>
    UnexpectedShutdown,

    BlueScreen,

    /// <summary>Falha ao ler ou gravar em um disco.</summary>
    DiskError,

    /// <summary>Erro relatado pelo processador.</summary>
    ProcessorError,

    /// <summary>Erro corrigido na memória.</summary>
    MemoryError,

    /// <summary>Erro numa placa ligada à placa-mãe.</summary>
    BoardError,
}

/// <summary>Uma anotação do Windows.</summary>
/// <remarks><see cref="Disk"/>: Número do disco, quando o evento diz qual foi.</remarks>
public sealed record SystemSignal(SignalKind Kind, DateTimeOffset When, int? Disk = null);

/// <summary>O que o Windows registrou nos últimos dias. <see cref="Signals"/> nulo: não deu para ler o registro.</summary>
public sealed record SystemSignals(IReadOnlyList<SystemSignal>? Signals)
{
    public const int Days = 30;

    public static readonly SystemSignals Unavailable = new((IReadOnlyList<SystemSignal>?)null);

    public bool IsAvailable => Signals is not null;

    public int Count(params ReadOnlySpan<SignalKind> kinds)
    {
        var count = 0;
        foreach (var signal in Signals ?? [])
        {
            count += kinds.Contains(signal.Kind) ? 1 : 0;
        }

        return count;
    }

    public SystemSignal? Last(params ReadOnlySpan<SignalKind> kinds)
    {
        SystemSignal? last = null;
        foreach (var signal in Signals ?? [])
        {
            if (kinds.Contains(signal.Kind) && (last is null || signal.When > last.When))
            {
                last = signal;
            }
        }

        return last;
    }

    /// <summary>Traduz um evento do registro. Nulo quando ele não fala de peça.</summary>
    public static SignalKind? Classify(string provider, int id) => (provider, id) switch
    {
        ("Microsoft-Windows-Kernel-Power", 41) => SignalKind.UnexpectedShutdown,
        ("Microsoft-Windows-WER-SystemErrorReporting", 1001) => SignalKind.BlueScreen,
        ("disk", 7 or 11 or 51 or 153 or 154) => SignalKind.DiskError,
        ("Microsoft-Windows-Ntfs" or "Ntfs", 55) => SignalKind.DiskError,
        ("Microsoft-Windows-WHEA-Logger", 18 or 19) => SignalKind.ProcessorError,
        ("Microsoft-Windows-WHEA-Logger", 46 or 47) => SignalKind.MemoryError,
        ("Microsoft-Windows-WHEA-Logger", 16 or 17) => SignalKind.BoardError,
        _ => null,
    };
}
