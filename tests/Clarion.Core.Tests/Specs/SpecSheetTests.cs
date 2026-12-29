using System.Text;
using Clarion.Core.Hardware;
using Clarion.Core.Specs;
using Clarion.Core.Tests.Hardware;

namespace Clarion.Core.Tests.Specs;

public class SpecSheetTests
{
    private static readonly PcSpecs s_specs = new()
    {
        Processor = new ProcessorSpec("Intel(R) Core(TM) i5-9400F CPU @ 2.90GHz") { Maker = "GenuineIntel", Cores = 6, Threads = 6, BaseMegahertz = 2904, L3Kilobytes = 9216 },
        Memory = new MemorySpec(
        [
            new MemoryModuleSpec("DIMM_A1", 8UL << 30) { TypeCode = 26, Speed = 2666, RatedSpeed = 3200, Maker = "Kingston", Serial = "RAMSERIAL" },
            new MemoryModuleSpec("DIMM_B1", 8UL << 30) { TypeCode = 26, Speed = 2666, Maker = "Kingston" },
        ]) { UsableBytes = (16UL << 30) - (100UL << 20), Slots = 4 },
        Board = new BoardSpec { Maker = "ASUSTeK COMPUTER INC.", Product = "PRIME B365M", Serial = "Default string", ComputerModel = "System Product Name" },
        Graphics = [new GraphicsSpec("NVIDIA GeForce GTX 1650") { MemoryBytes = 4UL << 30, DriverVersion = "32.0.15.6094" }],
        Networks = [new NetworkSpec("Realtek PCIe GbE", false) { IsConnected = true, BitsPerSecond = 1_000_000_000, Mac = "AA-BB-CC-DD-EE-FF", Addresses = ["192.168.0.10"] }],
        Sounds = [new SoundSpec("Realtek High Definition Audio")],
        Windows = new WindowsSpec { Edition = "Windows 11 Pro", Release = "25H2", Build = "26200.1", Architecture = "64 bits", ComputerName = "MEU-PC", UserName = "fulano", SecureBoot = true, Tpm = "2.0", Uefi = true },
    };

    private static HardwareSnapshot Health(params SystemSignal[] signals) => new(
        Samples.Now, [DiskStatus.From(Samples.Disk(), new DiskReading { TemperatureC = 39, UsedPercent = 6, MediaErrors = 0 })],
        [new GpuStatus("NVIDIA GeForce GTX 1650", 47, 90)], null, new SystemSignals(signals));

    [Fact]
    public void Parts_have_clean_names_and_a_state()
    {
        var parts = SpecBuilder.Build(s_specs, Health());

        Assert.Equal("Intel Core i5-9400F", parts[0].Name);
        Assert.Equal("6 núcleos, 6 threads", parts[0].Summary);
        Assert.Equal("16 GB DDR4", parts[1].Name);
        Assert.Equal("2 pentes, 2 encaixes livres", parts[1].Summary);
        Assert.Equal("Está em 47 °C. Fica quente a partir de 90 °C", parts[2].StateDetail);
        Assert.Equal("ASUS PRIME B365M", parts.Single(p => p.Kind == SpecKind.Board).Name);
        Assert.All(parts, p => Assert.Equal(PartState.Good, p.State));
        Assert.Equal(parts.Count, parts.Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void Hardware_errors_reach_the_right_part()
    {
        var parts = SpecBuilder.Build(s_specs, Health(new SystemSignal(SignalKind.MemoryError, Samples.Now)));

        Assert.Equal(PartState.Attention, parts.Single(p => p.Kind == SpecKind.Memory).State);
        Assert.Equal(PartState.Good, parts.Single(p => p.Kind == SpecKind.Processor).State);
    }

    [Fact]
    public void Without_the_event_log_the_state_is_unknown()
    {
        var parts = SpecBuilder.Build(s_specs, HardwareSnapshot.Empty);

        Assert.Equal(PartState.Unknown, parts[0].State);
    }

    [Fact]
    public void Two_equal_gpus_do_not_share_a_temperature()
    {
        var twin = s_specs with { Graphics = [s_specs.Graphics[0], s_specs.Graphics[0]] };
        var health = Health() with { Gpus = [new GpuStatus("NVIDIA GeForce GTX 1650", 47), new GpuStatus("NVIDIA GeForce GTX 1650", 60)] };

        Assert.All(SpecBuilder.Build(twin, health).Where(p => p.Kind == SpecKind.Graphics),
            p => Assert.False(p.Rows.Single(r => r.Label == "Temperatura").IsKnown));
    }

    [Fact]
    public void Soldered_memory_does_not_invent_free_slots()
    {
        Assert.Null(SpecBuilder.FreeSlots(new MemorySpec([new("A", 1), new("B", 1)]) { Slots = 1 }));
        Assert.Equal(0, SpecBuilder.FreeSlots(new MemorySpec([new("A", 1)]) { Slots = 1 }));
    }

    [Fact]
    public void Sheet_leaves_out_what_identifies_the_person_by_default()
    {
        var text = SpecSheet.Create(SpecBuilder.Build(s_specs, Health()), new SheetOptions(), Samples.Now).ToText();

        foreach (var secret in new[] { "RAMSERIAL", "SERIE123", "MEU-PC", "fulano", "AA-BB", "192.168" })
        {
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        }

        Assert.Contains("Intel Core i5-9400F", text, StringComparison.Ordinal);
        Assert.Contains("Vida restante: 94%", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Não informado", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Default string", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Sheet_includes_only_what_was_asked()
    {
        var parts = SpecBuilder.Build(s_specs, Health());

        var serials = SpecSheet.Create(parts, new SheetOptions { Serials = true }, Samples.Now).ToText();
        Assert.Contains("RAMSERIAL", serials, StringComparison.Ordinal);
        Assert.DoesNotContain("MEU-PC", serials, StringComparison.Ordinal);

        Assert.Contains("MEU-PC", SpecSheet.Create(parts, new SheetOptions { Identity = true }, Samples.Now).ToText(), StringComparison.Ordinal);
        Assert.Contains("192.168.0.10", SpecSheet.Create(parts, new SheetOptions { Network = true }, Samples.Now).ToText(), StringComparison.Ordinal);

        var bare = SpecSheet.Create(parts, new SheetOptions { Health = false }, Samples.Now).ToText();
        Assert.DoesNotContain("Vida restante", bare, StringComparison.Ordinal);
        Assert.DoesNotContain("Saúde das peças", bare, StringComparison.Ordinal);
    }

    [Fact]
    public void Pdf_is_well_formed_and_every_offset_points_to_its_object()
    {
        var disks = Enumerable.Range(0, 12).Select(i => DiskStatus.From(Samples.Disk(number: i), new DiskReading { TemperatureC = 39 })).ToArray();
        var sheet = SpecSheet.Create(SpecBuilder.Build(s_specs, Samples.Snapshot(disks)), new SheetOptions { Serials = true }, Samples.Now);
        var pdf = SpecSheetPdf.Write(sheet);
        var text = Encoding.Latin1.GetString(pdf);

        Assert.StartsWith("%PDF-1.4", text, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", text, StringComparison.Ordinal);
        Assert.True(text.Split("/Type /Page ").Length > 2, "deveria ter mais de uma página");

        var table = int.Parse(text[(text.LastIndexOf("startxref\n", StringComparison.Ordinal) + 10)..].Split('\n')[0], System.Globalization.CultureInfo.InvariantCulture);
        var rows = text[table..].Split('\n');
        Assert.Equal("xref", rows[0]);
        for (var i = 1; rows[2 + i].EndsWith("n ", StringComparison.Ordinal); i++)
        {
            var offset = int.Parse(rows[2 + i][..10], System.Globalization.CultureInfo.InvariantCulture);
            Assert.StartsWith($"{i} 0 obj", text[offset..], StringComparison.Ordinal);
        }

        if (Environment.GetEnvironmentVariable("CLARION_PDF") is { Length: > 0 } path)
        {
            File.WriteAllBytes(path, pdf);
        }
    }

    [Theory]
    [InlineData("To be filled by O.E.M.", null)]
    [InlineData("  00000000 ", null)]
    [InlineData("  Kingston   HyperX ", "Kingston HyperX")]
    public void Blank_answers_from_makers_are_not_answers(string raw, string? expected) => Assert.Equal(expected, SpecText.Clean(raw));

    [Theory]
    [InlineData("AMD Ryzen 5 3600 6-Core Processor", "AMD Ryzen 5 3600")]
    [InlineData("12th Gen Intel(R) Core(TM) i7-12700H", "Intel Core i7-12700H")]
    [InlineData("AMD Ryzen 7 5700G with Radeon Graphics", "AMD Ryzen 7 5700G")]
    public void Processor_name_loses_the_noise(string raw, string expected) => Assert.Equal(expected, SpecText.Processor(raw));

    [Fact]
    public void Long_values_wrap_without_losing_text()
    {
        var lines = PdfText.Wrap("um texto comprido com umapalavrasemespaconenhumquenaocabenalinha no fim", 9.5, 80);

        Assert.All(lines, l => Assert.True(PdfText.Width(l, 9.5) <= 80));
        Assert.Equal("umtextocompridocomumapalavrasemespaconenhumquenaocabenalinhanofim", string.Concat(lines).Replace(" ", "", StringComparison.Ordinal));
    }

    [Fact]
    public void Processor_temperature_is_in_the_sheet_only_with_health()
    {
        var health = Health() with { Processor = new ProcessorStatus(ProcessorHeatState.Reading, 58) };
        var parts = SpecBuilder.Build(s_specs, health);
        Assert.Contains("58 °C", SpecSheet.Create(parts, new SheetOptions { Health = true }, Samples.Now).ToText(), StringComparison.Ordinal);
        Assert.DoesNotContain("58 °C", SpecSheet.Create(parts, new SheetOptions { Health = false }, Samples.Now).ToText(), StringComparison.Ordinal);
    }
}
