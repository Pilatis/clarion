using Clarion.Core.Hardware;

namespace Clarion.Core.Tests.Hardware;

public class DiskReadingTests
{
    // ---------- NVMe ----------

    [Fact]
    public void Nvme_log_gives_the_numbers_of_the_standard()
    {
        var reading = NvmeHealthLog.Parse(Samples.Nvme())!;

        Assert.Equal(39, reading.TemperatureC);
        Assert.Equal(94, reading.LifePercent);
        Assert.Equal(13_312_000_000_000UL, reading.WrittenBytes);
        Assert.Equal(7412, reading.PowerOnHours);
        Assert.Equal(1200, reading.PowerCycles);
        Assert.Equal(33, reading.UnsafeShutdowns);
        Assert.Equal(0, reading.MediaErrors);
        Assert.Equal(NvmeWarnings.None, reading.Warnings);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0xFF)]
    public void Blank_nvme_log_is_not_a_reading(byte fill)
    {
        var log = new byte[NvmeHealthLog.Length];
        Array.Fill(log, fill);

        Assert.Null(NvmeHealthLog.Parse(log));
        Assert.Null(NvmeHealthLog.Parse(Samples.Nvme().AsSpan(0, 100)));
    }

    [Fact]
    public void Nvme_temperature_of_zero_kelvin_is_not_informed()
    {
        Assert.Null(NvmeHealthLog.Parse(Samples.Nvme(kelvin: 0))!.TemperatureC);
    }

    [Fact]
    public void Nvme_past_its_planned_wear_has_no_life_left()
    {
        Assert.Equal(0, NvmeHealthLog.Parse(Samples.Nvme(used: 130))!.LifePercent);
    }

    [Fact]
    public void Nvme_counter_bigger_than_64_bits_is_garbage()
    {
        var log = Samples.Nvme();
        log[128 + 8] = 1;

        Assert.Null(NvmeHealthLog.Parse(log)!.PowerOnHours);
    }

    // ---------- Estatísticas ATA ----------

    [Fact]
    public void Ata_pages_add_up_to_one_reading()
    {
        var reading = new DiskReading();
        reading = AtaStatistics.Add(reading, 1, Samples.AtaPage(1, (8, 800, true), (16, 5000, true), (24, 2_000_000_000, true)));
        reading = AtaStatistics.Add(reading, 4, Samples.AtaPage(4, (8, 0, true)));
        reading = AtaStatistics.Add(reading, 5, Samples.AtaPage(5, (8, 38, true), (88, 70, true)));
        reading = AtaStatistics.Add(reading, 7, Samples.AtaPage(7, (8, 12, true)));

        Assert.Equal(DiskSource.AtaStatistics, reading.Source);
        Assert.Equal(5000, reading.PowerOnHours);
        Assert.Equal(1_024_000_000_000UL, reading.WrittenBytes);
        Assert.Equal(0, reading.MediaErrors);
        Assert.Equal(38, reading.TemperatureC);
        Assert.Equal(70, reading.HotAtC);
        Assert.Equal(88, reading.LifePercent);
    }

    [Fact]
    public void Ata_value_marked_invalid_is_not_informed()
    {
        var reading = AtaStatistics.Add(new DiskReading(), 7, Samples.AtaPage(7, (8, 0, false)));

        Assert.Null(reading.UsedPercent);
        Assert.False(reading.HasData);
        Assert.Equal(DiskSource.None, reading.Source);
    }

    [Fact]
    public void Ata_page_with_the_wrong_number_is_ignored()
    {
        Assert.False(AtaStatistics.Add(new DiskReading(), 5, Samples.AtaPage(4, (8, 38, true))).HasData);
    }

    // ---------- S.M.A.R.T. ----------

    [Fact]
    public void Known_ssd_family_reports_life_and_writes()
    {
        var table = Samples.Smart((9, 100, 7412), (12, 100, 900), (194, 39, 0x0030_0012_0027), (231, 100, 94), (241, 100, 12_800));
        var reading = SmartTable.Parse(table, "KINGSTON SA400S37240G", "SBFK61K1", DiskKind.Ssd)!;

        Assert.Equal(94, reading.LifePercent);
        Assert.Equal(39, reading.TemperatureC);
        Assert.Equal(7412, reading.PowerOnHours);
        Assert.Equal(12_800UL << 30, reading.WrittenBytes);
    }

    [Fact]
    public void Unknown_ssd_never_gets_an_invented_life()
    {
        var table = Samples.Smart((5, 100, 3), (9, 100, 7412), (194, 39, 39), (231, 100, 94), (241, 100, 12_800));
        var reading = SmartTable.Parse(table, "SSD GENERICO", "X1", DiskKind.Ssd)!;

        Assert.Null(reading.LifePercent);
        Assert.Null(reading.WrittenBytes);
        Assert.Null(reading.ReallocatedSectors);
        Assert.Equal(39, reading.TemperatureC);
    }

    [Fact]
    public void Hdd_reports_its_sectors()
    {
        var reading = SmartTable.Parse(Samples.Smart((5, 90, 24), (9, 70, 21_000), (194, 110, 41), (197, 100, 8), (198, 100, 8)), "ST1000DM003", null, DiskKind.Hdd)!;

        Assert.Equal(24, reading.ReallocatedSectors);
        Assert.Equal(8, reading.PendingSectors);
        Assert.Equal(8, reading.MediaErrors);
        Assert.Null(reading.LifePercent);
    }

    [Fact]
    public void Hours_that_cannot_be_hours_are_not_informed()
    {
        Assert.Null(SmartTable.Parse(Samples.Smart((9, 70, 9_000_000)), "ST1000DM003", null, DiskKind.Hdd)!.PowerOnHours);
    }

    [Fact]
    public void Repeated_or_empty_attributes_are_not_a_smart_table()
    {
        Assert.Null(SmartTable.Parse(Samples.Smart((5, 1, 1), (5, 1, 1)), "X", null, DiskKind.Hdd));
        Assert.Null(SmartTable.Parse(new byte[SmartTable.Length], "X", null, DiskKind.Hdd));
        Assert.Null(SmartTable.Parse(new byte[10], "X", null, DiskKind.Hdd));
    }

    // ---------- Junção ----------

    [Fact]
    public void Completing_a_reading_keeps_what_it_already_had()
    {
        var first = new DiskReading { Source = DiskSource.NvmeLog, TemperatureC = 40, MediaErrors = 0 };
        var both = first.Or(new DiskReading { Source = DiskSource.Windows, TemperatureC = 99, PowerOnHours = 10, MediaErrors = 5 });

        Assert.Equal((40, 10L, 0L, DiskSource.NvmeLog), (both.TemperatureC, both.PowerOnHours, both.MediaErrors, both.Source));
    }
}
