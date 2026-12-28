using System.Text.Json;
using Clarion.Core.Hardware;
using Clarion.Core.IO;

namespace Clarion.Core.Tests.Hardware;

public sealed class HardwareHistoryTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "clarion-saude-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Same_hour_keeps_lowest_average_and_highest()
    {
        var history = new HardwareHistory()
            .Add(Samples.Snapshot(Samples.Now, new DiskReading { TemperatureC = 38 }))
            .Add(Samples.Snapshot(Samples.Now.AddMinutes(5), new DiskReading { TemperatureC = 44 }));

        var hour = Assert.Single(history.Parts[0].Hours);
        Assert.Equal((38, 44, 41d, 2), (hour.Minimum, hour.Maximum, hour.Average, hour.Samples));
        Assert.Equal(24, HardwareHistory.LastDay(history.Parts[0], Samples.Now).Count);
        Assert.Single(HardwareHistory.LastDay(history.Parts[0], Samples.Now), x => x.Heat is not null);
    }

    [Fact]
    public void Old_hours_leave_and_days_stay()
    {
        var history = new HardwareHistory()
            .Add(Samples.Snapshot(Samples.Now.AddDays(-5), new DiskReading { TemperatureC = 38 }))
            .Add(Samples.Snapshot(Samples.Now, new DiskReading { TemperatureC = 40 }));

        Assert.Single(history.Parts[0].Hours);
        Assert.Equal(2, history.Parts[0].Days.Count);
        var week = HardwareHistory.LastDays(history.Parts[0], Samples.Now, 7);
        Assert.Equal(38, week[1].Heat!.Maximum);
        Assert.Null(week[0].Heat);
        Assert.Equal(40, week[6].Heat!.Maximum);
    }

    [Fact]
    public void Lost_life_and_new_errors_are_changes()
    {
        var history = new HardwareHistory()
            .Add(Samples.Snapshot(Samples.Now, new DiskReading { UsedPercent = 5, MediaErrors = 0 }))
            .Add(Samples.Snapshot(Samples.Now.AddDays(1), new DiskReading { UsedPercent = 6, MediaErrors = 2 }));

        Assert.Equal([ChangeKind.Errors, ChangeKind.Life], history.Changes.Select(c => c.Kind));
        Assert.Equal((95L, 94L), (history.Changes[1].From, history.Changes[1].To));
    }

    [Fact]
    public void Sleeping_disk_does_not_enter_the_history()
    {
        var asleep = DiskStatus.From(Samples.Disk(DiskKind.Hdd), new DiskReading { TemperatureC = 30 }, asleep: true);

        Assert.Empty(new HardwareHistory().Add(Samples.Snapshot(asleep)).Parts);
    }

    [Fact]
    public void Hot_day_is_listed_once()
    {
        var history = new HardwareHistory();
        for (var i = 0; i < 5; i++)
        {
            history = history.Add(Samples.Snapshot(Samples.Now.AddMinutes(i * 5), new DiskReading { TemperatureC = 70 }));
        }

        Assert.Single(history.Changes);
    }

    [Fact]
    public void Store_survives_a_restart_and_a_broken_file()
    {
        var path = Path.Combine(_folder, "saude.json");
        var snapshot = Samples.Snapshot(Samples.Now, new DiskReading { TemperatureC = 38, UsedPercent = 6 });
        new JsonFileStore<HardwareHistory>(path).Update(h => h.Add(snapshot));

        var back = new JsonFileStore<HardwareHistory>(path).Current;
        Assert.Equal(38, back.Find(Samples.Disk().Key)!.LastReading!.TemperatureC);
        Assert.DoesNotContain("SERIE123", File.ReadAllText(path), StringComparison.Ordinal);

        File.WriteAllText(path, "{ quebrado");
        Assert.Empty(new JsonFileStore<HardwareHistory>(path).Current.Parts);
    }

    [Fact]
    public void Three_months_of_history_stay_small()
    {
        var history = new HardwareHistory();
        for (var day = 0; day < 120; day++)
        {
            for (var hour = 0; hour < 24; hour += 6)
            {
                history = history.Add(Samples.Snapshot(Samples.Now.AddDays(day).AddHours(hour), new DiskReading { TemperatureC = 38, UsedPercent = 6, MediaErrors = 0 }));
            }
        }

        Assert.InRange(history.Parts[0].Days.Count, 90, 94);
        Assert.InRange(JsonSerializer.Serialize(history).Length, 1, 60_000);
    }

    [Fact]
    public void Disk_use_needs_at_least_one_whole_day()
    {
        var today = DateOnly.FromDateTime(Samples.Now.LocalDateTime);
        var part = new PartHistory("a", "SSD") { Wear = [new(today, 94, 500, 0)] };
        Assert.Null(HardwareHistory.Use(part, today, 30));

        part = part with { Wear = [new(today.AddDays(-40), 97, 0, 0), new(today.AddDays(-10), 95, 100, 0), new(today, 94, 500, 2)] };
        var use = HardwareHistory.Use(part, today, 30)!;
        Assert.Equal((10, 400UL, 40UL, 95, 94, 2L), (use.Days, use.WrittenBytes!.Value, use.WrittenPerDay!.Value, use.LifeBefore!.Value, use.LifeNow!.Value, use.NewErrors!.Value));
    }

    // ---------- Avisos ----------

    [Fact]
    public void Failing_disk_is_told_once_and_again_when_it_gets_worse()
    {
        var disk = Samples.Disk(DiskKind.Hdd);
        var bad = Samples.Snapshot(Samples.Now, new DiskReading { PredictsFailure = true, PendingSectors = 8 }, disk);

        var (first, told) = HardwareWatch.Check([], bad);
        Assert.Equal(PartState.Critical, Assert.Single(first).State);

        var (second, told2) = HardwareWatch.Check(told, bad);
        Assert.Empty(second);

        var worse = Samples.Snapshot(Samples.Now, new DiskReading { PredictsFailure = true, PendingSectors = 16 }, disk);
        Assert.Single(HardwareWatch.Check(told2, worse).Alerts);
    }

    [Fact]
    public void Heat_is_told_only_when_it_lasts()
    {
        IReadOnlyList<ToldDisk> told = [];
        var alerts = new List<int>();
        for (var minute = 0; minute <= 60; minute += 5)
        {
            var (now, next) = HardwareWatch.Check(told, Samples.Snapshot(Samples.Now.AddMinutes(minute), new DiskReading { TemperatureC = 72 }));
            told = next;
            if (now.Count > 0)
            {
                alerts.Add(minute);
            }
        }

        Assert.Equal([10], alerts);
    }

    [Fact]
    public void Quick_heat_is_forgotten()
    {
        var (_, told) = HardwareWatch.Check([], Samples.Snapshot(Samples.Now, new DiskReading { TemperatureC = 72 }));
        (_, told) = HardwareWatch.Check(told, Samples.Snapshot(Samples.Now.AddMinutes(5), new DiskReading { TemperatureC = 50 }));
        var (alerts, _) = HardwareWatch.Check(told, Samples.Snapshot(Samples.Now.AddMinutes(12), new DiskReading { TemperatureC = 72 }));

        Assert.Empty(alerts);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }
}
