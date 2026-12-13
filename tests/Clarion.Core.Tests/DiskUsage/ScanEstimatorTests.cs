using Clarion.Core.DiskUsage;

namespace Clarion.Core.Tests.DiskUsage;

public class ScanEstimatorTests
{
    private const long Gb = 1024L * 1024 * 1024;

    [Fact]
    public void Unknown_total_gives_no_estimate()
    {
        var estimate = new ScanEstimator(null).Update(5 * Gb, TimeSpan.FromSeconds(30));

        Assert.Null(estimate.Fraction);
        Assert.Null(estimate.Remaining);
    }

    [Fact]
    public void Waits_for_warm_up_before_estimating_time()
    {
        var estimator = new ScanEstimator(100 * Gb);

        var estimate = estimator.Update(2 * Gb, TimeSpan.FromSeconds(1));

        Assert.Equal(0.02, estimate.Fraction!.Value, 3);
        Assert.Null(estimate.Remaining);
    }

    [Fact]
    public void Steady_speed_gives_the_expected_remaining_time()
    {
        // 1 GB por segundo, 100 GB no total: aos 20 s faltam uns 80 s.
        var estimator = new ScanEstimator(100 * Gb);
        ScanEstimate estimate = new(null, null);
        for (var second = 1; second <= 20; second++)
        {
            estimate = estimator.Update(second * Gb, TimeSpan.FromSeconds(second));
        }

        Assert.Equal(0.2, estimate.Fraction!.Value, 3);
        Assert.InRange(estimate.Remaining!.Value.TotalSeconds, 75, 85);
    }

    [Fact]
    public void Fraction_stops_at_99_percent_until_the_scan_ends()
    {
        var estimate = new ScanEstimator(10 * Gb).Update(12 * Gb, TimeSpan.FromSeconds(10));

        Assert.Equal(0.99, estimate.Fraction!.Value, 3);
    }

    [Fact]
    public void A_sudden_slow_folder_does_not_make_the_estimate_jump()
    {
        var estimator = new ScanEstimator(100 * Gb);
        TimeSpan? before = null;
        for (var second = 1; second <= 10; second++)
        {
            before = estimator.Update(second * Gb, TimeSpan.FromSeconds(second)).Remaining;
        }

        // Um segundo sem ler quase nada (muitos arquivos pequenos)
        var after = estimator.Update((10 * Gb) + 1, TimeSpan.FromSeconds(11)).Remaining;

        Assert.NotNull(before);
        Assert.InRange(after!.Value.TotalSeconds, before!.Value.TotalSeconds * 0.8, before.Value.TotalSeconds * 1.6);
    }
}
