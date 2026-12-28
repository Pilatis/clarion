using Clarion.Core.Hardware;

namespace Clarion.Core.Tests.Hardware;

public class DiskAssessmentTests
{
    [Fact]
    public void Healthy_disk_is_good()
    {
        var verdict = DiskAssessment.Evaluate(Samples.Disk(), new DiskReading { TemperatureC = 39, UsedPercent = 6, MediaErrors = 0 });

        Assert.Equal(PartState.Good, verdict.State);
        Assert.Null(verdict.Main);
    }

    [Fact]
    public void Disk_without_any_answer_is_unknown_not_good()
    {
        Assert.Equal(PartState.Unknown, DiskAssessment.Evaluate(Samples.Disk(windows: WindowsDiskHealth.Unknown), null).State);
    }

    [Fact]
    public void Disk_that_predicts_failure_is_critical()
    {
        var verdict = DiskAssessment.Evaluate(Samples.Disk(DiskKind.Hdd), new DiskReading { PredictsFailure = true, PendingSectors = 8, TemperatureC = 41 });

        Assert.Equal(PartState.Critical, verdict.State);
        Assert.Equal(DiskIssue.PredictsFailure, verdict.Main);
        Assert.Contains(DiskIssue.BadSectors, verdict.Issues);
    }

    [Theory]
    [InlineData(NvmeWarnings.SpareLow, DiskIssue.SpareLow)]
    [InlineData(NvmeWarnings.ReliabilityDegraded, DiskIssue.Unreliable)]
    [InlineData(NvmeWarnings.ReadOnly, DiskIssue.ReadOnly)]
    public void Nvme_own_warnings_are_critical(NvmeWarnings warning, DiskIssue issue)
    {
        var verdict = DiskAssessment.Evaluate(Samples.Disk(bus: DiskBus.Nvme), new DiskReading { Warnings = warning, TemperatureC = 40 });

        Assert.Equal((PartState.Critical, issue), (verdict.State, verdict.Main!.Value));
    }

    [Fact]
    public void Errors_and_wear_ask_for_attention_but_are_not_red()
    {
        Assert.Equal(PartState.Attention, DiskAssessment.Evaluate(Samples.Disk(), new DiskReading { MediaErrors = 1 }).State);
        Assert.Equal(PartState.Attention, DiskAssessment.Evaluate(Samples.Disk(), new DiskReading { UsedPercent = 90 }).State);
        Assert.Equal(PartState.Good, DiskAssessment.Evaluate(Samples.Disk(), new DiskReading { UsedPercent = 89 }).State);
    }

    [Fact]
    public void Heat_limit_follows_the_kind_of_disk_and_the_disk_itself()
    {
        Assert.Equal(55, DiskAssessment.HotAt(Samples.Disk(DiskKind.Hdd), null));
        Assert.Equal(65, DiskAssessment.HotAt(Samples.Disk(), null));
        Assert.Equal(75, DiskAssessment.HotAt(Samples.Disk(bus: DiskBus.Nvme), null));
        Assert.Equal(82, DiskAssessment.HotAt(Samples.Disk(bus: DiskBus.Nvme), new DiskReading { HotAtC = 82 }));
        Assert.Equal(75, DiskAssessment.HotAt(Samples.Disk(bus: DiskBus.Nvme), new DiskReading { HotAtC = 0 }));
    }

    [Fact]
    public void Worst_disk_and_state_come_from_the_most_serious_one()
    {
        var good = DiskStatus.From(Samples.Disk(), new DiskReading { TemperatureC = 39 });
        var bad = DiskStatus.From(Samples.Disk(DiskKind.Hdd, number: 1, name: "HD"), new DiskReading { PredictsFailure = true });
        var snapshot = Samples.Snapshot(good, bad);

        Assert.Same(bad, snapshot.WorstDisk);
        Assert.Equal(PartState.Critical, snapshot.DiskState);
        Assert.Equal(PartState.Unknown, HardwareSnapshot.Empty.DiskState);
    }

    [Fact]
    public void Gpu_and_battery_without_numbers_are_unknown()
    {
        Assert.Equal(PartState.Unknown, new GpuStatus("Vega", null).State);
        Assert.Equal(PartState.Attention, new GpuStatus("RTX", 90).State);
        Assert.Equal(PartState.Unknown, new BatteryStatus(0, 0, null, 80).State);
        Assert.Equal((82, PartState.Good), (new BatteryStatus(50_000, 41_000, 210, 80).HealthPercent!.Value, new BatteryStatus(50_000, 41_000, 210, 80).State));
    }

    [Theory]
    [InlineData("Microsoft-Windows-Kernel-Power", 41, SignalKind.UnexpectedShutdown)]
    [InlineData("disk", 7, SignalKind.DiskError)]
    [InlineData("Microsoft-Windows-WHEA-Logger", 47, SignalKind.MemoryError)]
    public void Windows_events_become_signals(string provider, int id, SignalKind kind)
    {
        Assert.Equal(kind, SystemSignals.Classify(provider, id));
        Assert.Null(SystemSignals.Classify("disk", 1));
    }

    [Fact]
    public void Unreadable_event_log_is_not_zero_errors()
    {
        Assert.False(SystemSignals.Unavailable.IsAvailable);
        Assert.True(new SystemSignals([]).IsAvailable);
    }
}
