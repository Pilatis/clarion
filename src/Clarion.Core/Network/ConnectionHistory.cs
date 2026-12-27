namespace Clarion.Core.Network;

/// <summary>De quem foi a queda.</summary>
public enum DropCause
{
    Unknown,
    Wifi,
    Router,
    Operator,
}

/// <summary>Uma queda da internet.</summary>
public sealed record ConnectionDrop(DateTimeOffset Start, TimeSpan Duration, DropCause Cause);

/// <summary>O que foi medido numa hora do dia.</summary>
/// <param name="Hour">Começo da hora.</param>
/// <param name="Samples">Quantas respostas entraram na média.</param>
/// <param name="AveragePing">Ping médio.</param>
/// <param name="Spikes">Respostas muito mais lentas que o normal.</param>
/// <param name="Drops">Quedas que começaram nessa hora.</param>
public sealed record HourReading(DateTimeOffset Hour, int Samples, double AveragePing, int Spikes, int Drops)
{
    /// <summary>Mais de 5% das respostas muito lentas: dá para sentir.</summary>
    public bool Unstable => Samples >= 20 && Spikes * 20 > Samples;
}

/// <summary>Tipos de ajuste que o Clarion faz na conexão.</summary>
public enum AdjustmentKind
{
    PreferFiveGhz,
    FastDns,
    WifiPower,
    LimitUpdates,
    Repair,
}

/// <summary>Um ajuste feito, com o que é preciso para voltar ao que era.</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Kind">O que foi feito.</param>
/// <param name="When">Quando.</param>
/// <param name="AdapterId">Adaptador de rede em que foi feito.</param>
/// <param name="Previous">Como estava antes (texto que só o próprio ajuste entende).</param>
/// <param name="Detail">Resultado medido, para o histórico.</param>
/// <param name="Pending">Começou e ainda não foi confirmado: se o Clarion fechar no meio, desfaz ao abrir.</param>
/// <param name="Undone">Já foi desfeito.</param>
/// <param name="Applied">O que foi colocado no lugar, quando há mais de uma opção (qual DNS, por exemplo).</param>
public sealed record AdjustmentRecord(
    Guid Id,
    AdjustmentKind Kind,
    DateTimeOffset When,
    string? AdapterId,
    string? Previous,
    string Detail,
    bool Pending = false,
    bool Undone = false,
    string? Applied = null)
{
    public bool CanUndo => Kind != AdjustmentKind.Repair && !Undone;
}

/// <summary>Tudo que a página Conexão guarda. Fica só neste PC.</summary>
public sealed record ConnectionHistory
{
    public static readonly TimeSpan KeepDrops = TimeSpan.FromDays(30);
    public static readonly TimeSpan KeepHours = TimeSpan.FromHours(49);
    private const int MaximumDrops = 300;
    private const int MaximumAdjustments = 60;

    public IReadOnlyList<ConnectionDrop> Drops { get; init; } = [];

    public IReadOnlyList<HourReading> Hours { get; init; } = [];

    public IReadOnlyList<AdjustmentRecord> Adjustments { get; init; } = [];

    /// <summary>Soma uma resposta à hora em que ela aconteceu.</summary>
    public ConnectionHistory AddPing(DateTimeOffset when, double milliseconds, bool spike)
    {
        var hour = HourOf(when);
        var reading = Hours.FirstOrDefault(h => h.Hour == hour) ?? new HourReading(hour, 0, 0, 0, 0);
        var samples = reading.Samples + 1;
        return With(reading with
        {
            Samples = samples,
            AveragePing = reading.AveragePing + ((milliseconds - reading.AveragePing) / samples),
            Spikes = reading.Spikes + (spike ? 1 : 0),
        }, when);
    }

    /// <summary>Registra uma queda que terminou.</summary>
    public ConnectionHistory AddDrop(ConnectionDrop drop)
    {
        ArgumentNullException.ThrowIfNull(drop);
        var hour = HourOf(drop.Start);
        var reading = Hours.FirstOrDefault(h => h.Hour == hour) ?? new HourReading(hour, 0, 0, 0, 0);
        var end = drop.Start + drop.Duration;
        return With(reading with { Drops = reading.Drops + 1 }, end) with
        {
            Drops = [drop, .. Drops.Where(d => end - d.Start < KeepDrops).Take(MaximumDrops - 1)],
        };
    }

    /// <summary>
    /// Guarda ou atualiza um ajuste. Os que ainda dá para desfazer nunca somem da lista. Quando um
    /// ajuste confirmado repete outro que ainda vale, os dois viram um só, que volta ao original.
    /// </summary>
    public ConnectionHistory Save(AdjustmentRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var others = Adjustments.ToList();
        if (record is { Pending: false, CanUndo: true })
        {
            var older = others.Where(a => a.Id != record.Id && a is { Pending: false, CanUndo: true } && a.Kind == record.Kind && a.AdapterId == record.AdapterId).ToList();
            if (older.Count > 0)
            {
                record = record with { Previous = older[^1].Previous };
                others.RemoveAll(older.Contains);
            }
        }

        var list = others.Any(a => a.Id == record.Id)
            ? others.Select(a => a.Id == record.Id ? record : a).ToList()
            : [record, .. others];
        return this with { Adjustments = [.. list.Where((a, i) => i < MaximumAdjustments || a.CanUndo)] };
    }

    public ConnectionHistory Forget(Guid id) => this with { Adjustments = [.. Adjustments.Where(a => a.Id != id)] };

    /// <summary>As 24 horas até agora, com buracos quando o PC estava desligado ou o Clarion, fechado.</summary>
    public IReadOnlyList<(DateTimeOffset Hour, HourReading? Reading)> LastDay(DateTimeOffset now)
    {
        var last = HourOf(now);
        return [.. Enumerable.Range(0, 24).Select(i => last.AddHours(i - 23)).Select(h => (h, Hours.FirstOrDefault(r => r.Hour == h)))];
    }

    private ConnectionHistory With(HourReading reading, DateTimeOffset now) => this with
    {
        Hours = [.. Hours.Where(h => h.Hour != reading.Hour && now - h.Hour < KeepHours).Append(reading).OrderBy(h => h.Hour)],
    };

    private static DateTimeOffset HourOf(DateTimeOffset when) =>
        new(when.Year, when.Month, when.Day, when.Hour, 0, 0, when.Offset);
}
