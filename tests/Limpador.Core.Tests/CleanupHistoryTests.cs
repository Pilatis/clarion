using Limpador.Core.History;

namespace Limpador.Core.Tests;

public sealed class CleanupHistoryTests : IDisposable
{
    private static readonly TimeSpan s_brasilia = TimeSpan.FromHours(-3);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "limpador-tests-" + Guid.NewGuid().ToString("N"));

    private static HistoryEntry Disk(int day, int hour, long bytes) =>
        new(new DateTimeOffset(2026, 12, day, hour, 0, 0, s_brasilia), HistoryKind.Disco, bytes, 10, "Limpeza");

    [Fact]
    public void Saves_and_loads_from_disk()
    {
        var path = Path.Combine(_folder, "history.json");
        var history = new CleanupHistory(path);
        history.Add(Disk(10, 9, 1000));
        history.Add(new HistoryEntry(DateTimeOffset.UnixEpoch, HistoryKind.Memoria, 500, 3, "Automática"));

        var reloaded = new CleanupHistory(path);

        Assert.Equal(2, reloaded.Entries.Count);
        Assert.Equal(1000, reloaded.TotalFreed(HistoryKind.Disco));
        Assert.Equal(500, reloaded.TotalFreed(HistoryKind.Memoria));
        Assert.Equal(HistoryKind.Disco, reloaded.Entries[0].Kind); // mais recente primeiro
    }

    [Fact]
    public void Broken_file_starts_empty()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "history.json");
        File.WriteAllText(path, "{ isso não é json");

        Assert.Empty(new CleanupHistory(path).Entries);
    }

    [Fact]
    public void Keeps_only_the_most_recent_entries()
    {
        var history = new CleanupHistory(null);
        for (var i = 0; i < CleanupHistory.MaxEntries + 20; i++)
        {
            history.Add(new HistoryEntry(DateTimeOffset.UnixEpoch.AddMinutes(i), HistoryKind.Disco, 1, 1, "x"));
        }

        Assert.Equal(CleanupHistory.MaxEntries, history.Entries.Count);
        Assert.Equal(DateTimeOffset.UnixEpoch.AddMinutes(CleanupHistory.MaxEntries + 19), history.Entries[0].When);
    }

    [Fact]
    public void Daily_totals_use_the_local_day_and_fill_gaps()
    {
        var history = new CleanupHistory(null);
        history.Add(Disk(11, 9, 100));
        history.Add(Disk(11, 22, 50)); // 22h em Brasília ainda é dia 11, mesmo sendo dia 12 em UTC
        history.Add(Disk(13, 8, 70));
        history.Add(Disk(1, 8, 999)); // fora da janela

        var days = history.Daily(3, new DateOnly(2026, 12, 13), s_brasilia);

        Assert.Equal([150L, 0L, 70L], days.Select(d => d.DiskBytes));
        Assert.Equal(new DateOnly(2026, 12, 11), days[0].Day);
    }

    [Fact]
    public void Raises_added()
    {
        var history = new CleanupHistory(null);
        HistoryEntry? raised = null;
        history.Added += (_, e) => raised = e;

        history.Add(Disk(10, 9, 1));

        Assert.NotNull(raised);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }
}
