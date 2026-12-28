using Clarion.Core.Hardware;

namespace Clarion.Core.Tests.Hardware;

public class HardwareTextTests
{
    [Fact]
    public void Missing_numbers_are_said_not_faked()
    {
        Assert.Equal("Não informado", HardwareText.Degrees(null));
        Assert.Equal("Não informado", HardwareText.Percent(null));
        Assert.Equal("Não informado", HardwareText.Count(null));
        Assert.Equal("Nenhum", HardwareText.Count(0));
        Assert.Equal("7.412 horas", HardwareText.Hours(7412));
    }

    [Theory]
    [InlineData(240_057_409_536UL, "240 GB")]
    [InlineData(1_000_204_886_016UL, "1 TB")]
    [InlineData(1_920_383_410_176UL, "1,92 TB")]
    public void Disk_size_matches_the_box(ulong bytes, string text) => Assert.Equal(text, HardwareText.DiskSize(bytes));

    [Fact]
    public void Disk_is_named_the_way_people_know_it()
    {
        Assert.Equal("SATA, disco C:", HardwareText.Where(Samples.Disk()));
        Assert.Equal("NVMe, discos C:, D: e E:", HardwareText.Where(Samples.Disk(bus: DiskBus.Nvme, letters: ["C:", "D:", "E:"])));
        Assert.Equal("O SSD 240 GB (C:)", HardwareText.Place(Samples.Disk()));
        Assert.Equal("O disco 240 GB (C:)", HardwareText.Place(Samples.Disk(DiskKind.Unknown)));
    }

    [Fact]
    public void Summary_puts_the_failing_disk_first()
    {
        var bad = DiskStatus.From(Samples.Disk(DiskKind.Hdd, letters: ["D:"]), new DiskReading { PredictsFailure = true });

        Assert.Equal("Copie seus arquivos do disco D:", HardwareText.Summary(Samples.Snapshot(bad)).Title);
        Assert.Equal("Pode falhar", HardwareText.Badge(bad));
        Assert.Contains("não conserta", HardwareText.Explain(bad), StringComparison.Ordinal);
    }

    [Fact]
    public void Summary_only_mentions_what_was_read()
    {
        var good = DiskStatus.From(Samples.Disk(), new DiskReading { TemperatureC = 39 });
        var silent = DiskStatus.From(Samples.Disk(bus: DiskBus.Usb, number: 1, windows: WindowsDiskHealth.Unknown), null);

        var (title, text) = HardwareText.Summary(Samples.Snapshot(good, silent));

        Assert.Equal("Suas peças estão bem", title);
        Assert.Equal("Conferi o disco e o que o Windows registrou. Um disco não informa a saúde. Se algo mudar, eu aviso.", text);
        Assert.Equal("As peças não informaram a saúde", HardwareText.Summary(HardwareSnapshot.Empty).Title);
    }

    [Fact]
    public void Dates_are_close_to_how_people_talk()
    {
        Assert.Equal("hoje, 09:02", HardwareText.When(Samples.Now.AddMinutes(-28), Samples.Now));
        Assert.Equal("ontem, 22:14", HardwareText.When(new DateTimeOffset(2026, 12, 28, 1, 14, 0, TimeSpan.Zero), Samples.Now));
        Assert.Equal("08/12, 09:30", HardwareText.When(Samples.Now.AddDays(-20), Samples.Now));
    }
}
