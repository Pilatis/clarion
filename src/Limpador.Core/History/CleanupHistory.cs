using System.Text.Json;
using System.Text.Json.Serialization;

namespace Limpador.Core.History;

/// <summary>O que foi limpo: espaço em disco ou memória RAM.</summary>
public enum HistoryKind
{
    Disco,
    Memoria,
}

/// <summary>Uma limpeza feita pelo app.</summary>
public sealed record HistoryEntry(DateTimeOffset When, HistoryKind Kind, long FreedBytes, int Items, string Origin);

/// <summary>Total de um dia, para o gráfico.</summary>
public sealed record DailyTotal(DateOnly Day, long DiskBytes, long MemoryBytes);

/// <summary>
/// Histórico das limpezas, guardado num arquivo JSON. Fica com as últimas
/// <see cref="MaxEntries"/> e nunca derruba o app se o arquivo estiver estragado.
/// </summary>
public sealed class CleanupHistory
{
    public const int MaxEntries = 500;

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
            if (_entries.Count > MaxEntries)
            {
                _entries.RemoveRange(0, _entries.Count - MaxEntries);
            }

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
            return _entries.Count(e => e.Kind == kind);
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

    private static List<HistoryEntry> Load(string? filePath)
    {
        try
        {
            if (filePath is null || !File.Exists(filePath))
            {
                return [];
            }

            var text = File.ReadAllText(filePath);
            return JsonSerializer.Deserialize<List<HistoryEntry>>(text, s_options) ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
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
            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var temp = _filePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_entries, s_options));
            File.Move(temp, _filePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Não conseguir salvar o histórico não pode atrapalhar a limpeza.
        }
    }
}
