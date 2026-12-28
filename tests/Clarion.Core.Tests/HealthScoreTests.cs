using Clarion.Core.Hardware;
using Clarion.Core.Health;
using Clarion.Core.Security;

namespace Clarion.Core.Tests;

public class HealthScoreTests
{
    private const long Gb = 1024L * 1024 * 1024;

    [Fact]
    public void Healthy_pc_scores_100()
    {
        var report = HealthScore.Evaluate(new HealthInput(0.5, 40, 0));

        Assert.Equal(100, report.Score);
        Assert.Equal(HealthLevel.Good, report.Level);
        Assert.Equal(HealthIssue.None, report.MainIssue);
    }

    [Fact]
    public void Full_disk_costs_the_maximum_disk_penalty()
    {
        var report = HealthScore.Evaluate(new HealthInput(1.0, 0, null));

        Assert.Equal(100 - HealthScore.MaxDiskPenalty, report.Score);
        Assert.Equal(HealthIssue.DiskAlmostFull, report.MainIssue);
    }

    [Fact]
    public void Memory_penalty_grows_linearly_above_comfort_level()
    {
        var half = HealthScore.Evaluate(new HealthInput(0, 80, null));
        var full = HealthScore.Evaluate(new HealthInput(0, 100, null));

        Assert.InRange(half.Score, 87, 88);
        Assert.Equal(100 - HealthScore.MaxMemoryPenalty, full.Score);
        Assert.Equal(HealthIssue.MemoryHigh, full.MainIssue);
    }

    [Fact]
    public void Junk_penalty_is_capped()
    {
        var report = HealthScore.Evaluate(new HealthInput(0, 0, 500 * Gb));

        Assert.Equal(100 - HealthScore.MaxJunkPenalty, report.Score);
        Assert.Equal(HealthIssue.JunkFound, report.MainIssue);
    }

    [Fact]
    public void Unscanned_junk_does_not_cost_points()
    {
        var report = HealthScore.Evaluate(new HealthInput(0.5, 50, null));

        Assert.Equal(100, report.Score);
    }

    [Fact]
    public void Nearly_full_disk_with_some_junk_is_poor_and_points_at_the_disk()
    {
        var report = HealthScore.Evaluate(new HealthInput(0.96, 72, (long)(4.7 * Gb)));

        Assert.InRange(report.Score, 40, 50);
        Assert.Equal(HealthLevel.Poor, report.Level);
        Assert.Equal(HealthIssue.DiskAlmostFull, report.MainIssue);
    }

    [Theory]
    [InlineData(double.NaN, 50)]
    [InlineData(-1, -10)]
    [InlineData(2, 500)]
    public void Out_of_range_input_stays_within_0_and_100(double disk, double memory)
    {
        var report = HealthScore.Evaluate(new HealthInput(disk, memory, -5));

        Assert.InRange(report.Score, 0, 100);
    }

    [Fact]
    public void Failing_disk_outranks_everything()
    {
        var report = HealthScore.Evaluate(new HealthInput(0.2, 20, 0, ProtectionState.ThreatFound, PartState.Critical));

        Assert.Equal(HealthScore.FailingDiskCeiling, report.Score);
        Assert.Equal((HealthLevel.Poor, HealthIssue.DiskFailing), (report.Level, report.MainIssue));
    }

    [Fact]
    public void Disk_in_attention_costs_a_little_and_unknown_costs_nothing()
    {
        var worn = HealthScore.Evaluate(new HealthInput(0.2, 20, 0, Disks: PartState.Attention));

        Assert.Equal((100 - HealthScore.WornDiskPenalty, HealthIssue.DiskWorn), (worn.Score, worn.MainIssue));
        Assert.Equal(100, HealthScore.Evaluate(new HealthInput(0.2, 20, 0, Disks: PartState.Unknown)).Score);
    }
}
