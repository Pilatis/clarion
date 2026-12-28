using System.Text.Json;
using Clarion.Core.Network;

namespace Clarion.Core.Tests.Network;

public class ConnectionHistoryTests
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 28, 2, 0, 0, TimeSpan.FromHours(-3));

    private static ConnectionGlance Glance(double seconds, double? ping, bool online = true, AdapterBytes? bytes = null, int? signal = null) =>
        new(s_start.AddSeconds(seconds), true, true, true, online, ping, bytes, signal);

    private static HourReading Record(params ConnectionGlance[] glances)
    {
        var recorder = new ConnectionRecorder();
        return glances.Aggregate(new ConnectionHistory(), (h, g) => h.Add(recorder.Add(g, spike: false, down: false))).Hours[0];
    }

    [Fact]
    public void Hour_keeps_what_was_measured()
    {
        var hour = Record(
            Glance(0, 20, bytes: new AdapterBytes("a", 1_000, 100, TimeSpan.FromSeconds(0)), signal: 80),
            Glance(5, 30, bytes: new AdapterBytes("a", 6_000, 600, TimeSpan.FromSeconds(5)), signal: 60),
            Glance(10, 25, bytes: new AdapterBytes("a", 7_000, 700, TimeSpan.FromSeconds(10)), signal: 70));

        Assert.Equal((3, 25.0, 20.0, 30.0), (hour.Samples, hour.AveragePing, hour.MinimumPing, hour.MaximumPing));
        Assert.Equal((7.5, 2), (hour.JitterMs, hour.JitterSamples));
        Assert.Equal((6_000, 600), (hour.DownBytes, hour.UpBytes));
        Assert.Equal((8_000.0, 800.0), (hour.PeakDown, hour.PeakUp));
        Assert.Equal((70.0, 60), (hour.AverageSignal, hour.MinimumSignal));
        Assert.Equal(TimeSpan.FromSeconds(10), hour.Covered);
        Assert.Equal(0, hour.LossPercent);
    }

    [Fact]
    public void Lost_answers_count_when_the_next_one_arrives()
    {
        var hour = Record(Glance(0, 20), Glance(5, null), Glance(6, null, online: false), Glance(7, 40));

        Assert.Equal((2, 4), (hour.Lost, hour.Asked));
        Assert.Equal(50, hour.LossPercent);

        // Com uma perda no meio, as duas respostas não são vizinhas.
        Assert.Equal(0, hour.JitterSamples);
    }

    [Fact]
    public void Time_without_internet_is_downtime_and_not_loss()
    {
        var recorder = new ConnectionRecorder();
        recorder.Add(Glance(0, 20), false, down: false);
        recorder.Add(Glance(5, null, online: false), false, down: false);
        recorder.Add(Glance(6, null, online: false), false, down: false);
        recorder.Add(Glance(7, null, online: false), false, down: true);

        Assert.Equal(0, recorder.Add(Glance(8, 20), false, down: false).Lost);
    }

    [Fact]
    public void Blocked_ping_is_not_loss()
    {
        var never = Record([.. Enumerable.Range(0, 30).Select(i => Glance(i * 5, null))]);
        Assert.Null(never.LossPercent);

        var later = Record([Glance(0, 20), .. Enumerable.Range(1, 30).Select(i => Glance(i * 5, null)), Glance(160, 20)]);
        Assert.Equal(0, later.LossPercent);
    }

    [Fact]
    public void Sleeping_time_is_not_measured_and_makes_no_peak()
    {
        var hour = Record(
            Glance(0, 20, bytes: new AdapterBytes("a", 0, 0, TimeSpan.Zero)),
            Glance(1800, 20, bytes: new AdapterBytes("a", 5_000, 0, TimeSpan.FromSeconds(1))));

        Assert.Equal((TimeSpan.Zero, 0.0, 5_000, 0), (hour.Covered, hour.PeakDown, hour.DownBytes, hour.JitterSamples));
    }

    [Fact]
    public void A_minute_of_measurements_is_not_enough_to_call_the_hour_unstable()
    {
        // O caso real: três respostas lentas nas primeiras 40 medidas pintavam a hora de amarelo.
        var history = new ConnectionHistory();
        for (var i = 0; i < 40; i++)
        {
            history = history.Add(new ConnectionSample(s_start.AddSeconds(2 * i), i < 3 ? 200 : 20) { Spike = i < 3 });
        }

        Assert.False(history.Hours[0].Unstable);
        Assert.False(history.Hours[0].HasEnough);

        for (var i = 0; i < 40; i++)
        {
            history = history.Add(new ConnectionSample(s_start.AddSeconds(100 + i), i < 3 ? 200 : 20) { Spike = i < 3 });
        }

        Assert.True(history.Hours[0].Unstable);
    }

    [Fact]
    public void Drop_is_split_between_the_hours_it_crossed()
    {
        var history = new ConnectionHistory().AddDrop(new ConnectionDrop(s_start.AddMinutes(50), TimeSpan.FromMinutes(90), DropCause.Operator));

        Assert.Equal([10, 60, 20], history.Hours.Select(h => h.Downtime.TotalMinutes));
        Assert.Equal([1, 0, 0], history.Hours.Select(h => h.Drops));
        Assert.All(history.Hours, h => Assert.True(h.WentDown));
    }

    [Fact]
    public void Last_day_and_last_days_have_gaps_and_old_data_leaves()
    {
        var history = new ConnectionHistory()
            .Add(new ConnectionSample(s_start.AddDays(-40), 99))
            .Add(new ConnectionSample(s_start.AddDays(-1), 10))
            .Add(new ConnectionSample(s_start.AddHours(-1), 20))
            .Add(new ConnectionSample(s_start, 40));

        var day = history.LastDay(s_start);
        Assert.Equal((24, 2), (day.Count, day.Count(d => d.Reading is not null)));
        Assert.Equal(2, day[^1].Start.Hour);

        var week = history.LastDays(s_start, 7);
        Assert.Equal((7, 2), (week.Count, week.Count(d => d.Reading is not null)));
        Assert.Equal((2, 30.0), (week[^1].Reading!.Samples, week[^1].Reading!.AveragePing));
        Assert.Equal(3, history.Hours.Count);
    }

    [Fact]
    public void Combined_averages_weigh_by_the_number_of_measurements()
    {
        var one = new HourReading(s_start, 90, 10, 1, 0) { MinimumPing = 5, MaximumPing = 50, JitterMs = 2, JitterSamples = 90, Asked = 100, Lost = 10, DownBytes = 5, PeakDown = 7 };
        var other = new HourReading(s_start.AddHours(1), 10, 110, 2, 1) { MinimumPing = 9, MaximumPing = 300, JitterMs = 12, JitterSamples = 10, Asked = 10, DownBytes = 6, PeakDown = 3 };

        var both = HourReading.Combine(s_start, [one, null, other])!;

        Assert.Equal((100, 20.0, 3, 1), (both.Samples, both.AveragePing, both.Spikes, both.Drops));
        Assert.Equal((5.0, 300.0, 3.0), (both.MinimumPing, both.MaximumPing, both.JitterMs));
        Assert.Equal((11, 7.0, 10), (both.DownBytes, both.PeakDown, both.Lost));
        Assert.Null(HourReading.Combine(s_start, []));
    }

    [Fact]
    public void Hours_saved_by_the_first_version_are_kept()
    {
        const string old = """{"Hour":"2026-12-28T02:00:00-03:00","Samples":105,"AveragePing":23.15,"Spikes":3,"Drops":0,"Unstable":false}""";

        var hour = JsonSerializer.Deserialize<HourReading>(old)!;

        Assert.Equal((105, 23.15, false, false), (hour.Samples, hour.AveragePing, hour.HasDetails, hour.Unstable));
        Assert.Null(hour.LossPercent);
        Assert.Equal(TimeSpan.FromSeconds(5), JsonSerializer.Deserialize<HourReading>(JsonSerializer.Serialize(hour with { Covered = TimeSpan.FromSeconds(5) }))!.Covered);
    }
}
