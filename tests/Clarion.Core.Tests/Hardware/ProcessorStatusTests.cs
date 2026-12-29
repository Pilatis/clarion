using Clarion.Core.Hardware;

namespace Clarion.Core.Tests.Hardware;

public class ProcessorStatusTests
{
    private static KeyValuePair<string, float?> Sensor(string name, float? value) => new(name, value);

    private static HardwareSnapshot At(DateTimeOffset when, ProcessorStatus processor, HardwareSnapshot? before = null) =>
        Samples.Snapshot() with { When = when, Processor = processor.After(before ?? HardwareSnapshot.Empty, when) };

    private static ProcessorStatus Reading(int celsius, int? maximum = null) => new(ProcessorHeatState.Reading, celsius, maximum);

    [Fact]
    public void Intel_uses_the_whole_processor_and_its_own_limit()
    {
        var (now, maximum) = ProcessorStatus.FromSensors(
        [
            Sensor("Core Max", 62), Sensor("Core Average", 55), Sensor("CPU Core #1", 62), Sensor("CPU Core #2", 48), Sensor("CPU Package", 63.4f),
            Sensor("CPU Core #1 Distance to TjMax", 38), Sensor("CPU Core #2 Distance to TjMax", 52),
        ]);
        Assert.Equal((63, 100), (now, maximum));
    }

    [Fact]
    public void Amd_ignores_the_reading_with_the_added_offset()
    {
        Assert.Equal((50, null), ProcessorStatus.FromSensors([Sensor("Core (Tctl)", 70), Sensor("Core (Tdie)", 50), Sensor("CCD1 (Tdie)", 48)]));
        Assert.Equal((57, null), ProcessorStatus.FromSensors([Sensor("Core (Tctl/Tdie)", 56.6f)]));
    }

    [Fact]
    public void Without_a_general_sensor_the_hottest_core_counts() =>
        Assert.Equal(51, ProcessorStatus.FromSensors([Sensor("CPU Core #1", 44), Sensor("CPU Core #2", 51), Sensor("CPU Core #2 Distance to TjMax", 74)]).Now);

    [Theory]
    [InlineData(0f)]
    [InlineData(-49f)]
    [InlineData(255f)]
    [InlineData(float.NaN)]
    [InlineData(null)]
    public void A_sensor_without_answer_never_becomes_a_number(float? value) =>
        Assert.Equal((null, null), ProcessorStatus.FromSensors([Sensor("CPU Package", value), Sensor("CPU Package Distance to TjMax", 100)]));

    [Theory]
    [InlineData(null, 95)]
    [InlineData(100, 95)]
    [InlineData(105, 100)]
    [InlineData(0, 95)]
    public void Limit_follows_the_processor(int? maximum, int limit) => Assert.Equal(limit, Reading(50, maximum).Limit);

    [Fact]
    public void Only_heat_that_lasts_becomes_a_problem()
    {
        var first = At(Samples.Now, Reading(97));
        var second = At(Samples.Now.AddMinutes(5), Reading(98), first);
        var third = At(Samples.Now.AddMinutes(10), Reading(97), second);
        Assert.Equal([PartState.Good, PartState.Good, PartState.Attention], [first.Processor!.State, second.Processor!.State, third.Processor!.State]);
        Assert.Equal(PartState.Attention, third.State);
        Assert.Equal("O processador está quente demais", HardwareText.Summary(third).Title);

        var cooled = At(Samples.Now.AddMinutes(15), Reading(60), third);
        Assert.Equal(PartState.Good, cooled.Processor!.State);
        Assert.False(At(Samples.Now.AddMinutes(20), Reading(97), cooled).Processor!.IsHotForLong);
    }

    [Fact]
    public void Sleeping_does_not_count_as_heat()
    {
        var before = At(Samples.Now, Reading(97));
        Assert.False(At(Samples.Now.AddHours(8), Reading(97), before).Processor!.IsHotForLong);
    }

    [Fact]
    public void Lasting_heat_is_told_once_in_twelve_hours()
    {
        var hot = At(Samples.Now, Reading(97) with { IsHotForLong = true }) with { Processor = Reading(97) with { IsHotForLong = true } };
        var (alerts, told) = HardwareWatch.Check([], hot);
        Assert.Equal("O processador está quente demais", Assert.Single(alerts).Title);
        Assert.Empty(HardwareWatch.Check(told, hot with { When = Samples.Now.AddHours(11) }).Alerts);
        Assert.Single(HardwareWatch.Check(told, hot with { When = Samples.Now.AddHours(12) }).Alerts);
    }

    [Fact]
    public void History_keeps_the_processor_and_skips_silence()
    {
        var history = new HardwareHistory().Add(At(Samples.Now, Reading(61))).Add(At(Samples.Now, new ProcessorStatus(ProcessorHeatState.Silent)));
        var day = Assert.Single(history.Find(HardwareHistory.ProcessorKey)!.Days);
        Assert.Equal((61, 1, 0), (day.Maximum, day.Samples, day.HotSamples));
    }

    [Fact]
    public void Every_state_has_its_own_explanation()
    {
        var texts = Enum.GetValues<ProcessorHeatState>().Select(s => HardwareText.Explain(new ProcessorStatus(s))).ToList();
        Assert.Equal(texts.Count, texts.Distinct().Count());
    }
}
