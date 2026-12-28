using System.Text.Json.Serialization;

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

/// <summary>O que uma olhada na conexão acrescentou às medições.</summary>
/// <param name="When">Quando.</param>
/// <param name="PingMs">Resposta da internet, se houve.</param>
public sealed record ConnectionSample(DateTimeOffset When, double? PingMs = null)
{
    /// <summary>A resposta foi bem mais lenta que o normal.</summary>
    public bool Spike { get; init; }

    /// <summary>Perguntas sem resposta entre a resposta anterior e esta.</summary>
    public int Lost { get; init; }

    /// <summary>Diferença para a resposta anterior.</summary>
    public double? ChangeMs { get; init; }

    /// <summary>Tempo acompanhado desde a olhada anterior.</summary>
    public TimeSpan Covered { get; init; }

    /// <summary>O que passou pelo adaptador desde a olhada anterior.</summary>
    public AdapterTraffic? Traffic { get; init; }

    /// <summary>Sinal do Wi-Fi, de 0 a 100.</summary>
    public int? Signal { get; init; }
}

/// <summary>O que foi medido num período: uma hora do dia ou várias somadas.</summary>
/// <param name="Hour">Começo do período.</param>
/// <param name="Samples">Quantas respostas entraram na média.</param>
/// <param name="AveragePing">Ping médio.</param>
/// <param name="Spikes">Respostas muito mais lentas que o normal.</param>
/// <param name="Drops">Quedas que começaram no período.</param>
public sealed record HourReading(DateTimeOffset Hour, int Samples, double AveragePing, int Spikes, int Drops)
{
    /// <summary>Com menos medidas que isto (uns 5 minutos), não dá para dizer como foi a hora.</summary>
    public const int EnoughSamples = 60;

    // Horas gravadas pelas primeiras versões só têm o ping médio: o resto fica vazio.
    public double? MinimumPing { get; init; }

    public double? MaximumPing { get; init; }

    /// <summary>Oscilação: quanto uma resposta difere da anterior, em média.</summary>
    public double JitterMs { get; init; }

    public int JitterSamples { get; init; }

    /// <summary>Perguntas feitas desde que a perda passou a ser contada.</summary>
    public int Asked { get; init; }

    public int Lost { get; init; }

    /// <summary>Tempo em que o Clarion acompanhou a conexão.</summary>
    public TimeSpan Covered { get; init; }

    /// <summary>Tempo sem internet.</summary>
    public TimeSpan Downtime { get; init; }

    public long DownBytes { get; init; }

    public long UpBytes { get; init; }

    /// <summary>Maior velocidade entre duas olhadas, em bits por segundo.</summary>
    public double PeakDown { get; init; }

    public double PeakUp { get; init; }

    public double AverageSignal { get; init; }

    public int SignalSamples { get; init; }

    public int? MinimumSignal { get; init; }

    /// <summary>Tem as medições novas, e não só o ping.</summary>
    [JsonIgnore]
    public bool HasDetails => Covered > TimeSpan.Zero;

    /// <summary>Tem medidas suficientes para dizer se a conexão estava boa.</summary>
    [JsonIgnore]
    public bool HasEnough => Samples + Lost >= EnoughSamples;

    /// <summary>Mais de 5% das respostas muito lentas ou perdidas: dá para sentir.</summary>
    [JsonIgnore]
    public bool Unstable => HasEnough && (Spikes + Lost) * 20 > Samples + Lost;

    [JsonIgnore]
    public bool WentDown => Drops > 0 || Downtime > TimeSpan.Zero;

    [JsonIgnore]
    public double? LossPercent => Asked == 0 ? null : 100.0 * Lost / Asked;

    public HourReading Add(ConnectionSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        var next = this with
        {
            Covered = Covered + sample.Covered,
            Asked = Asked + sample.Lost + (sample.PingMs is null ? 0 : 1),
            Lost = Lost + sample.Lost,
        };
        if (sample.PingMs is { } ping)
        {
            next = next with
            {
                Samples = Samples + 1,
                AveragePing = Mean(AveragePing, Samples, ping, 1),
                Spikes = Spikes + (sample.Spike ? 1 : 0),
                MinimumPing = Math.Min(MinimumPing ?? ping, ping),
                MaximumPing = Math.Max(MaximumPing ?? ping, ping),
            };
        }

        if (sample.ChangeMs is { } change)
        {
            next = next with { JitterMs = Mean(JitterMs, JitterSamples, change, 1), JitterSamples = JitterSamples + 1 };
        }

        if (sample.Traffic is { } traffic)
        {
            // Num intervalo comprido (o PC dormiu), os bytes contam, mas a velocidade não diz nada.
            var speed = sample.Covered > TimeSpan.Zero;
            next = next with
            {
                DownBytes = DownBytes + traffic.DownBytes,
                UpBytes = UpBytes + traffic.UpBytes,
                PeakDown = speed ? Math.Max(PeakDown, traffic.DownBitsPerSecond) : PeakDown,
                PeakUp = speed ? Math.Max(PeakUp, traffic.UpBitsPerSecond) : PeakUp,
            };
        }

        if (sample.Signal is { } signal)
        {
            next = next with
            {
                AverageSignal = Mean(AverageSignal, SignalSamples, signal, 1),
                SignalSamples = SignalSamples + 1,
                MinimumSignal = Math.Min(MinimumSignal ?? signal, signal),
            };
        }

        return next;
    }

    /// <summary>Soma várias horas numa só. Nulo se não há nenhuma. As médias pesam pelo número de medidas.</summary>
    public static HourReading? Combine(DateTimeOffset start, IEnumerable<HourReading?> readings)
    {
        ArgumentNullException.ThrowIfNull(readings);
        return readings.OfType<HourReading>().Aggregate((HourReading?)null, (sum, r) => sum is null ? r with { Hour = start } : sum with
        {
            Samples = sum.Samples + r.Samples,
            AveragePing = Mean(sum.AveragePing, sum.Samples, r.AveragePing, r.Samples),
            Spikes = sum.Spikes + r.Spikes,
            Drops = sum.Drops + r.Drops,
            MinimumPing = Pick(sum.MinimumPing, r.MinimumPing, Math.Min),
            MaximumPing = Pick(sum.MaximumPing, r.MaximumPing, Math.Max),
            JitterMs = Mean(sum.JitterMs, sum.JitterSamples, r.JitterMs, r.JitterSamples),
            JitterSamples = sum.JitterSamples + r.JitterSamples,
            Asked = sum.Asked + r.Asked,
            Lost = sum.Lost + r.Lost,
            Covered = sum.Covered + r.Covered,
            Downtime = sum.Downtime + r.Downtime,
            DownBytes = sum.DownBytes + r.DownBytes,
            UpBytes = sum.UpBytes + r.UpBytes,
            PeakDown = Math.Max(sum.PeakDown, r.PeakDown),
            PeakUp = Math.Max(sum.PeakUp, r.PeakUp),
            AverageSignal = Mean(sum.AverageSignal, sum.SignalSamples, r.AverageSignal, r.SignalSamples),
            SignalSamples = sum.SignalSamples + r.SignalSamples,
            MinimumSignal = Pick(sum.MinimumSignal, r.MinimumSignal, Math.Min),
        });
    }

    private static double Mean(double a, int countA, double b, int countB) =>
        countA + countB == 0 ? 0 : a + ((b - a) * countB / (countA + countB));

    private static T? Pick<T>(T? a, T? b, Func<T, T, T> choose)
        where T : struct => a is { } x && b is { } y ? choose(x, y) : a ?? b;
}

/// <summary>Uma barra do histórico: uma hora ou um dia. Sem medição quando o PC estava desligado ou o Clarion, fechado.</summary>
public sealed record HistorySlot(DateTimeOffset Start, TimeSpan Length, HourReading? Reading)
{
    /// <summary>Só o ping entra nesta conta: há dias bons com uma hora ruim no meio.</summary>
    public int UnstableHours { get; init; }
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
    public static readonly TimeSpan KeepHours = TimeSpan.FromDays(31);
    private const int MaximumDrops = 300;
    private const int MaximumAdjustments = 60;

    public IReadOnlyList<ConnectionDrop> Drops { get; init; } = [];

    public IReadOnlyList<HourReading> Hours { get; init; } = [];

    public IReadOnlyList<AdjustmentRecord> Adjustments { get; init; } = [];

    /// <summary>Soma uma olhada à hora em que ela aconteceu.</summary>
    public ConnectionHistory Add(ConnectionSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return With(HourAt(sample.When).Add(sample), sample.When);
    }

    /// <summary>Registra uma queda que terminou. O tempo sem internet é dividido entre as horas em que ela passou.</summary>
    public ConnectionHistory AddDrop(ConnectionDrop drop)
    {
        ArgumentNullException.ThrowIfNull(drop);
        var end = drop.Start + drop.Duration;
        var first = HourAt(drop.Start);
        var history = With(first with { Drops = first.Drops + 1 }, end);
        for (var from = drop.Start; from < end;)
        {
            var next = HourOf(from).AddHours(1);
            var to = next < end ? next : end;
            var hour = history.HourAt(from);
            history = history.With(hour with { Downtime = hour.Downtime + (to - from) }, end);
            from = to;
        }

        return history with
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

    /// <summary>As 24 horas até agora, uma por uma.</summary>
    public IReadOnlyList<HistorySlot> LastDay(DateTimeOffset now)
    {
        var last = HourOf(now);
        return [.. Enumerable.Range(0, 24).Select(i => last.AddHours(i - 23)).Select(h =>
        {
            var reading = Hours.FirstOrDefault(r => r.Hour == h);
            return new HistorySlot(h, TimeSpan.FromHours(1), reading) { UnstableHours = reading is { Unstable: true } ? 1 : 0 };
        })];
    }

    /// <summary>Os últimos dias, contando hoje.</summary>
    public IReadOnlyList<HistorySlot> LastDays(DateTimeOffset now, int days)
    {
        var today = new DateTimeOffset(now.Date, now.Offset);
        return [.. Enumerable.Range(0, days).Select(i => today.AddDays(i - days + 1)).Select(d =>
        {
            var hours = Hours.Where(h => h.Hour >= d && h.Hour < d.AddDays(1)).ToList();
            return new HistorySlot(d, TimeSpan.FromDays(1), HourReading.Combine(d, hours)) { UnstableHours = hours.Count(h => h.Unstable) };
        })];
    }

    private HourReading HourAt(DateTimeOffset when) =>
        Hours.FirstOrDefault(h => h.Hour == HourOf(when)) ?? new HourReading(HourOf(when), 0, 0, 0, 0);

    private ConnectionHistory With(HourReading reading, DateTimeOffset now) => this with
    {
        Hours = [.. Hours.Where(h => h.Hour != reading.Hour && now - h.Hour < KeepHours).Append(reading).OrderBy(h => h.Hour)],
    };

    private static DateTimeOffset HourOf(DateTimeOffset when) =>
        new(when.Year, when.Month, when.Day, when.Hour, 0, 0, when.Offset);
}
