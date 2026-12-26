using Clarion.Core.Schedule;

namespace Clarion.Core.Tests;

public class ScanScheduleTests
{
    // 26/12/2026 é um sábado.
    private static readonly DateTime s_saturdayNoon = new(2026, 12, 26, 12, 0, 0);

    [Fact]
    public void Weekly_last_slot_is_the_most_recent_chosen_day_and_hour()
    {
        var schedule = new ScanSchedule(ScanFrequency.Weekly, DayOfWeek.Monday, 10);

        Assert.Equal(new DateTime(2026, 12, 21, 10, 0, 0), schedule.LastSlot(s_saturdayNoon));
        Assert.Equal(new DateTime(2026, 12, 28, 10, 0, 0), schedule.NextSlot(s_saturdayNoon));
    }

    [Fact]
    public void Same_day_before_the_hour_counts_the_previous_week()
    {
        var schedule = new ScanSchedule(ScanFrequency.Weekly, DayOfWeek.Saturday, 14);

        Assert.Equal(new DateTime(2026, 12, 19, 14, 0, 0), schedule.LastSlot(s_saturdayNoon));
        Assert.Equal("hoje às 14:00", schedule.Describe(s_saturdayNoon));
    }

    [Fact]
    public void Daily_runs_once_per_day_after_the_hour()
    {
        var schedule = new ScanSchedule(ScanFrequency.Daily, DayOfWeek.Monday, 9);

        Assert.True(schedule.IsDue(s_saturdayNoon, new DateTime(2026, 12, 25, 22, 0, 0)));
        Assert.False(schedule.IsDue(s_saturdayNoon, new DateTime(2026, 12, 26, 9, 30, 0)));
        Assert.Equal("amanhã às 09:00", schedule.Describe(s_saturdayNoon));
    }

    [Fact]
    public void Missed_slot_runs_once_when_the_app_opens_later()
    {
        var schedule = new ScanSchedule(ScanFrequency.Weekly, DayOfWeek.Monday, 10);
        var lastRun = new DateTime(2026, 12, 10, 10, 0, 0); // PC ficou desligado por duas semanas

        Assert.True(schedule.IsDue(s_saturdayNoon, lastRun));
        Assert.False(schedule.IsDue(s_saturdayNoon, s_saturdayNoon));
    }

    [Fact]
    public void Never_runs_without_a_starting_point() =>
        Assert.False(new ScanSchedule(ScanFrequency.Daily, DayOfWeek.Monday, 9).IsDue(s_saturdayNoon, null));
}
