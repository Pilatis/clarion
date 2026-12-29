using System.Text.Json.Serialization;

namespace Clarion.Core.Hardware;

/// <summary>Temperatura num período: menor, média e maior.</summary>
public sealed record HeatPeriod(DateTimeOffset Start, int Minimum, int Maximum, double Sum, int Samples, int HotSamples = 0)
{
    [JsonIgnore]
    public double Average => Samples > 0 ? Sum / Samples : 0;

    public HeatPeriod Add(int celsius, bool hot) => this with
    {
        Minimum = Math.Min(Minimum, celsius),
        Maximum = Math.Max(Maximum, celsius),
        Sum = Sum + celsius,
        Samples = Samples + 1,
        HotSamples = HotSamples + (hot ? 1 : 0),
    };

    public static HeatPeriod First(DateTimeOffset start, int celsius, bool hot) => new(start, celsius, celsius, celsius, 1, hot ? 1 : 0);
}

/// <summary>O desgaste no fim de um dia.</summary>
public sealed record WearDay(DateOnly Day, int? LifePercent, ulong? WrittenBytes, long? Errors);

/// <summary>O histórico de uma peça.</summary>
public sealed record PartHistory(string Key, string Name)
{
    public IReadOnlyList<HeatPeriod> Hours { get; init; } = [];

    public IReadOnlyList<HeatPeriod> Days { get; init; } = [];

    public IReadOnlyList<WearDay> Wear { get; init; } = [];

    /// <summary>A última leitura completa: vale enquanto o HD dorme.</summary>
    public DiskReading? LastReading { get; init; }
}

/// <summary>Algo que mudou em uma peça.</summary>
public enum ChangeKind
{
    Life,
    Errors,
    Hot,
}

public sealed record HardwareChange(DateTimeOffset When, ChangeKind Kind, string Part, long From, long To);

/// <summary>O que a pessoa já sabe sobre um disco, para o mesmo aviso não voltar a cada abertura.</summary>
public sealed record ToldDisk(string Key)
{
    public IReadOnlyList<DiskIssue> Issues { get; init; } = [];

    /// <summary>Quantos erros o disco tinha no último aviso.</summary>
    public long Errors { get; init; }

    public DateTimeOffset? HotSince { get; init; }

    public DateTimeOffset? HotToldAt { get; init; }
}

/// <summary>
/// Tudo que a Saúde do PC lembra. Horas valem por dois dias e dias, por três meses, então o arquivo
/// fica pequeno.
/// </summary>
public sealed record HardwareHistory
{
    private const int MostChanges = 40;
    private static readonly TimeSpan s_hours = TimeSpan.FromHours(48);
    private static readonly TimeSpan s_days = TimeSpan.FromDays(92);

    public IReadOnlyList<PartHistory> Parts { get; init; } = [];

    /// <summary>Do mais novo para o mais velho.</summary>
    public IReadOnlyList<HardwareChange> Changes { get; init; } = [];

    public IReadOnlyList<ToldDisk> Told { get; init; } = [];

    public PartHistory? Find(string key) => Parts.FirstOrDefault(p => p.Key == key);

    /// <summary>Chave do processador no histórico.</summary>
    public const string ProcessorKey = "cpu";

    /// <summary>Chave de uma placa de vídeo no histórico.</summary>
    public static string GpuKey(string name) => "gpu:" + name;

    /// <summary>Guarda uma leitura. Disco dormindo não entra: o número dele é antigo.</summary>
    public HardwareHistory Add(HardwareSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var parts = Parts.ToDictionary(p => p.Key);
        var changes = new List<HardwareChange>();
        foreach (var status in snapshot.Disks)
        {
            if (status is { Asleep: false, Reading: { HasData: true } reading })
            {
                var key = status.Disk.Key;
                var part = parts.GetValueOrDefault(key) ?? new PartHistory(key, status.Disk.Name);
                parts[key] = AddDisk(part, status, reading, snapshot.When, changes);
            }
        }

        foreach (var gpu in snapshot.Gpus)
        {
            if (gpu.TemperatureC is { } celsius)
            {
                var key = GpuKey(gpu.Name);
                var part = parts.GetValueOrDefault(key) ?? new PartHistory(key, gpu.Name);
                parts[key] = AddHeat(part, celsius, celsius >= gpu.Limit, snapshot.When, changes);
            }
        }

        if (snapshot.Processor is { TemperatureC: { } heat } processor)
        {
            var part = parts.GetValueOrDefault(ProcessorKey) ?? new PartHistory(ProcessorKey, "Processador");
            parts[ProcessorKey] = AddHeat(part, heat, processor.IsHot, snapshot.When, changes);
        }

        return this with
        {
            Parts = [.. parts.Values],
            Changes = changes.Count == 0 ? Changes : [.. Enumerable.Reverse(changes).Concat(Changes).Take(MostChanges)],
        };
    }

    private static PartHistory AddDisk(PartHistory part, DiskStatus status, DiskReading reading, DateTimeOffset now, List<HardwareChange> changes)
    {
        var before = part.LastReading;
        if (before?.LifePercent is { } oldLife && reading.LifePercent is { } life && life < oldLife)
        {
            changes.Add(new HardwareChange(now, ChangeKind.Life, part.Name, oldLife, life));
        }

        if (before is not null && Errors(before) is { } oldErrors && Errors(reading) is { } errors && errors > oldErrors)
        {
            changes.Add(new HardwareChange(now, ChangeKind.Errors, part.Name, oldErrors, errors));
        }

        var today = DateOnly.FromDateTime(now.LocalDateTime);
        var wear = new WearDay(today, reading.LifePercent, reading.WrittenBytes, Errors(reading));
        part = part with
        {
            LastReading = reading,
            Wear = [.. part.Wear.Where(w => w.Day != today && w.Day > today.AddDays(-(int)s_days.TotalDays)), wear],
        };
        return reading.TemperatureC is { } celsius ? AddHeat(part, celsius, celsius >= status.HotAtC, now, changes) : part;
    }

    private static PartHistory AddHeat(PartHistory part, int celsius, bool hot, DateTimeOffset now, List<HardwareChange> changes)
    {
        var day = new DateTimeOffset(now.Date, now.Offset);
        var hour = day.AddHours(now.Hour);

        // Um dia quente aparece uma vez só na lista do que mudou.
        if (hot && part.Days.LastOrDefault(d => d.Start == day) is not { HotSamples: > 0 })
        {
            changes.Add(new HardwareChange(now, ChangeKind.Hot, part.Name, 0, celsius));
        }

        return part with
        {
            Hours = Put(part.Hours, hour, now - s_hours, celsius, hot),
            Days = Put(part.Days, day, now - s_days, celsius, hot),
        };
    }

    private static List<HeatPeriod> Put(IReadOnlyList<HeatPeriod> periods, DateTimeOffset start, DateTimeOffset oldest, int celsius, bool hot)
    {
        var list = new List<HeatPeriod>(periods.Count + 1);
        var found = false;
        foreach (var period in periods)
        {
            if (period.Start == start)
            {
                list.Add(period.Add(celsius, hot));
                found = true;
            }
            else if (period.Start > oldest)
            {
                list.Add(period);
            }
        }

        if (!found)
        {
            list.Add(HeatPeriod.First(start, celsius, hot));
        }

        return list;
    }

    /// <summary>Todos os erros do disco num número só. Nulo quando ele não conta nenhum.</summary>
    public static long? Errors(DiskReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        return (reading.MediaErrors, reading.PendingSectors, reading.ReallocatedSectors) is (null, null, null)
            ? null
            : (reading.MediaErrors ?? 0) + (reading.PendingSectors ?? 0) + (reading.ReallocatedSectors ?? 0);
    }

    /// <summary>As últimas 24 horas de uma peça, uma casa por hora. Nulo onde nada foi medido.</summary>
    public static IReadOnlyList<(DateTimeOffset Start, HeatPeriod? Heat)> LastDay(PartHistory? part, DateTimeOffset now)
    {
        var hour = new DateTimeOffset(now.Date, now.Offset).AddHours(now.Hour);
        return [.. Enumerable.Range(0, 24).Select(i => hour.AddHours(i - 23)).Select(start => (start, part?.Hours.FirstOrDefault(h => h.Start == start)))];
    }

    /// <summary>Os últimos dias de uma peça, contando hoje.</summary>
    public static IReadOnlyList<(DateTimeOffset Start, HeatPeriod? Heat)> LastDays(PartHistory? part, DateTimeOffset now, int days)
    {
        var today = now.Date;
        return
        [
            .. Enumerable.Range(0, days).Select(i => today.AddDays(i - days + 1))
                .Select(day => (new DateTimeOffset(day, now.Offset), part?.Days.FirstOrDefault(d => d.Start.Date == day))),
        ];
    }

    /// <summary>
    /// Quanto um disco foi usado nos últimos dias. Nulo com menos de um dia inteiro de histórico: dividir
    /// algumas horas por dia daria um número enganoso.
    /// </summary>
    public static DiskUse? Use(PartHistory? part, DateOnly today, int days)
    {
        var wear = part?.Wear.Where(w => w.Day > today.AddDays(-days)).OrderBy(w => w.Day).ToList();
        if (wear is not { Count: > 1 })
        {
            return null;
        }

        var (first, last) = (wear[0], wear[^1]);
        var span = last.Day.DayNumber - first.Day.DayNumber;
        return new DiskUse(
            span,
            last.WrittenBytes >= first.WrittenBytes ? last.WrittenBytes - first.WrittenBytes : null,
            first.LifePercent,
            last.LifePercent,
            last.Errors is { } now && first.Errors is { } before ? Math.Max(0, now - before) : null);
    }
}

/// <summary>O uso de um disco num período.</summary>
/// <remarks><see cref="Days"/>: quantos dias o histórico cobre de verdade.</remarks>
public sealed record DiskUse(int Days, ulong? WrittenBytes, int? LifeBefore, int? LifeNow, long? NewErrors)
{
    public ulong? WrittenPerDay => WrittenBytes / (ulong)Math.Max(1, Days);
}
