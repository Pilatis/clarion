using Clarion.Core.Drivers;

namespace Clarion.Core.Tests;

public class DriverInventoryTests
{
    private static readonly DateTime s_now = new(2026, 12, 26);
    private static readonly ComputerInfo s_dell = new("Dell Inc.", "Inspiron 15 3520");

    private static DriverRecord Driver(string id, string name, string cls, string provider, DateTime? date, bool? signed = true) =>
        new(id, name, cls, provider, provider, "1.0", date, signed, null, "oem1.inf", null);

    [Fact]
    public void Windows_drivers_with_the_2006_date_are_not_old()
    {
        var driver = Driver("a", "Teclado HID", "Keyboard", "Microsoft", new DateTime(2006, 6, 21));

        Assert.Equal(DriverAge.Windows, DriverInventory.AgeOf(driver, s_now));
        Assert.False(DriverInventory.Assess(driver, 0, s_dell, s_now).NeedsAttention);
    }

    [Theory]
    [InlineData(2026, DriverAge.Recent)]
    [InlineData(2024, DriverAge.Check)]
    [InlineData(2021, DriverAge.Old)]
    public void Vendor_drivers_are_classified_by_age(int year, DriverAge expected) =>
        Assert.Equal(expected, DriverInventory.AgeOf(Driver("a", "Wi-Fi", "Net", "Realtek", new DateTime(year, 3, 1)), s_now));

    [Fact]
    public void Devices_without_a_driver_are_added_from_the_problem_list_and_come_first()
    {
        var list = DriverInventory.Build(
            [Driver("gpu", "NVIDIA GeForce RTX 3050", "Display", "NVIDIA", new DateTime(2026, 10, 1))],
            [new DeviceProblem("x", "Controlador de rede", "Net", null, 28), new DeviceProblem("gpu", null, null, null, 0)],
            s_dell,
            s_now);

        Assert.Equal(2, list.Count);
        Assert.Equal(DriverHealth.Missing, list[0].Health);
        Assert.Equal("Não tem driver instalado.", list[0].ProblemText);
        Assert.Equal(DriverHealth.Ok, list[1].Health);
    }

    [Fact]
    public void Update_points_to_the_chip_vendor_then_the_pc_brand_then_windows_update()
    {
        Assert.Equal("Site da NVIDIA", DriverInventory.SourceFor(Driver("a", "GPU", "Display", "NVIDIA", null), s_dell).Label);
        Assert.Equal("Suporte da Dell", DriverInventory.SourceFor(Driver("a", "Touchpad", "Mouse", "ELAN", null), s_dell).Label);
        Assert.True(DriverInventory.SourceFor(Driver("a", "USB", "USB", "Microsoft", null), s_dell).IsWindowsUpdate);
        Assert.True(DriverInventory.SourceFor(Driver("a", "Leitor", "USB", "Genesys", null), new ComputerInfo("Positivo", null)).IsWindowsUpdate);
    }

    [Fact]
    public void Summary_counts_attention_problems_old_and_unsigned()
    {
        var list = DriverInventory.Build(
        [
            Driver("1", "Som", "Media", "Realtek", new DateTime(2020, 1, 1)),
            Driver("2", "Vídeo", "Display", "Intel", new DateTime(2026, 1, 1), signed: false),
            Driver("3", "Ponte PCI", "System", "Microsoft", new DateTime(2006, 6, 21)),
        ],
        [],
        s_dell,
        s_now);

        var summary = DriverInventory.Summarize(list);

        Assert.Equal(3, summary.Total);
        Assert.Equal(2, summary.Main);
        Assert.Equal(2, summary.Attention);
        Assert.Equal(1, summary.Old);
        Assert.Equal(1, summary.NotSigned);
        Assert.Equal(1, summary.FromWindows);
    }
}
