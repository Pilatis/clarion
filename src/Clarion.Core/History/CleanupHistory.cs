using System.Text.Json;
using System.Text.Json.Serialization;
using Clarion.Core.IO;

namespace Clarion.Core.History;

/// <summary>O que foi limpo: espaço em disco ou memória RAM.</summary>
public enum HistoryKind
{
    Disco,
    Memoria,
}

/// <summary>Uma limpeza feita pelo app, ou várias do mesmo dia resumidas numa linha (Times diz quantas).</summary>
public sealed record HistoryEntry(DateTimeOffset When, HistoryKind Kind, long FreedBytes, int Items, string Origin, int Times = 1);

/// <summary>Total de um dia, para o gráfico.</summary>
public sealed record DailyTotal(DateOnly Day, long DiskBytes, long MemoryBytes);

/// <summary>
/// Histórico das limpezas, guardado num arquivo JSON. Cada tipo tem o próprio limite
/// (<see cref="MaxEntries"/>): a limpeza automática de memória roda muitas vezes por dia e não pode
/// empurrar para fora as limpezas de disco. Nunca derruba o app se o arquivo estiver estragado.
/// </summary>
public sealed class CleanupHistory
{
    /// <summary>Linhas guardadas de cada tipo.</summary>
    public const int MaxEntries = 500;

    /// <summary>As mais recentes ficam uma a uma; as outras viram um total por dia.</summary>
    private const int KeptInFull = 100;

    private static readonly JsonSerializerOptions s_options = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string? _filePath;
    private readonly List<HistoryEntry> _entries;
    private readonly Lock _gate = new();

    /// <param name="filePath">Arquivo onde salvar, ou null para manter só em memória (testes).</param>
    public CleanupHistory(string? filePath)
    {
        _filePath = filePath;
        _entries = Load(filePath);
    }

    public event EventHandler<HistoryEntry>? Added;

    /// <summary>Da mais recente para a mais antiga.</summary>
    public IReadOnlyList<HistoryEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                return [.. _entries.OrderByDescending(e => e.When)];
            }
        }
    }

    public void Add(HistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (_gate)
        {
            _entries.Add(entry);
            MakeRoom(entry.Kind);
            Save();
        }

        Added?.Invoke(this, entry);
    }

    public long TotalFreed(HistoryKind kind)
    {
        lock (_gate)
        {
            return _entries.Where(e => e.Kind == kind).Sum(e => e.FreedBytes);
        }
    }

    public int Count(HistoryKind kind)
    {
        lock (_gate)
        {
            return _entries.Where(e => e.Kind == kind).Sum(e => e.Times);
        }
    }

    /// <summary>Um total por dia nos últimos <paramref name="days"/> dias, incluindo dias sem limpeza.</summary>
    /// <param name="days">Quantos dias, terminando em <paramref name="today"/>.</param>
    /// <param name="today">O dia de hoje no fuso do usuário.</param>
    /// <param name="offset">Fuso do usuário, para agrupar pelo dia local.</param>
    public IReadOnlyList<DailyTotal> Daily(int days, DateOnly today, TimeSpan offset)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(days);
        var first = today.AddDays(-(days - 1));
        Dictionary<DateOnly, (long Disk, long Memory)> sums = [];
        lock (_gate)
        {
            foreach (var entry in _entries)
            {
                var day = DateOnly.FromDateTime(entry.When.ToOffset(offset).DateTime);
                if (day < first || day > today)
                {
                    continue;
                }

                var current = sums.GetValueOrDefault(day);
                sums[day] = entry.Kind == HistoryKind.Disco
                    ? (current.Disk + entry.FreedBytes, current.Memory)
                    : (current.Disk, current.Memory + entry.FreedBytes);
            }
        }

        return [.. Enumerable.Range(0, days).Select(i =>
        {
            var day = first.AddDays(i);
            var sum = sums.GetValueOrDefault(day);
            return new DailyTotal(day, sum.Disk, sum.Memory);
        })];
    }

    /// <summary>Passou do limite: resume os dias antigos e, só se ainda não couber, esquece os mais velhos.</summary>
    private void MakeRoom(HistoryKind kind)
    {
        var same = _entries.Where(e => e.Kind == kind).OrderBy(e => e.When).ToList();
        if (same.Count <= MaxEntries)
        {
            return;
        }

        var recent = same.TakeLast(KeptInFull);
        var days = same.SkipLast(KeptInFull)
            .GroupBy(e => (e.When.Date, e.When.Offset, e.Origin))
            .Select(g => g.Last() with
            {
                FreedBytes = g.Sum(e => e.FreedBytes),
                Items = (int)Math.Min(int.MaxValue, g.Sum(e => (long)e.Items)),
                Times = g.Sum(e => e.Times),
            });
        var kept = days.Concat(recent).TakeLast(MaxEntries).ToList();
        _entries.RemoveAll(e => e.Kind == kind);
        _entries.AddRange(kept);
    }

    private static List<HistoryEntry> Load(string? filePath)
    {
        try
        {
            return filePath is not null && SafeFile.Read(filePath) is { } text
                ? JsonSerializer.Deserialize<List<HistoryEntry>>(text, s_options) ?? []
                : [];
        }
        catch (JsonException)
        {
            SafeFile.KeepBroken(filePath!);
            return [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void Save()
    {
        if (_filePath is null)
        {
            return;
        }

        try
        {
            SafeFile.Write(_filePath, JsonSerializer.Serialize(_entries, s_options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Não conseguir salvar o histórico não pode atrapalhar a limpeza.
        }
    }
}
