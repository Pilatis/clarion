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

    /// <summary>Os eventos do registro que falam de peças. É a lista usada tanto para procurar quanto para traduzir.</summary>
    public static IReadOnlyList<SignalSource> Sources { get; } =
    [
        new("Microsoft-Windows-Kernel-Power", SignalKind.UnexpectedShutdown, 41),
        new("Microsoft-Windows-WER-SystemErrorReporting", SignalKind.BlueScreen, 1001),
        new("disk", SignalKind.DiskError, 7, 11, 51, 153, 154),
        new("Ntfs", SignalKind.DiskError, 55),
        new("Microsoft-Windows-Ntfs", SignalKind.DiskError, 55),
        new("Microsoft-Windows-WHEA-Logger", SignalKind.ProcessorError, 18, 19),
        new("Microsoft-Windows-WHEA-Logger", SignalKind.MemoryError, 46, 47),
        new("Microsoft-Windows-WHEA-Logger", SignalKind.BoardError, 16, 17),
    ];

    /// <summary>Traduz um evento do registro. Nulo quando ele não fala de peça.</summary>
    public static SignalKind? Classify(string provider, int id) =>
        Sources.FirstOrDefault(s => s.Provider.Equals(provider, StringComparison.OrdinalIgnoreCase) && s.Ids.Contains(id))?.Kind;

    /// <summary>
    /// Fica só com os erros dos discos internos. Pen drive tirado sem ejetar também gera erro de disco,
    /// e isso não é defeito.
    /// </summary>
    public SystemSignals OnlyFrom(IReadOnlyList<DiskIdentity> disks) => Signals is null ? this
        : new([.. Signals.Where(s => s.Disk is not { } number || disks.Any(d => d.Number == number && !d.IsExternal))]);
}

/// <summary>Uma origem do registro do Windows e os eventos dela que interessam.</summary>
public sealed record SignalSource(string Provider, SignalKind Kind, params IReadOnlyList<int> Ids);
