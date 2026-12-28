using Clarion.Core.Hardware;
using Clarion.Core.Processes;
using Clarion.Core.Slowness;
using Clarion.Core.Tests.Hardware;

namespace Clarion.Core.Tests.Slowness;

public class SlownessDiagnosisTests
{
    private const long Gb = 1024L * 1024 * 1024;

    /// <summary>Um PC com folga em tudo.</summary>
    private static SlownessReading Calm { get; } = new()
    {
        Processor = new ProcessorReading(12, 110),
        Memory = new MemoryReading(55, 8 * Gb, 14 * Gb, 3),
        Disk = new DriveReading("C:", 90 * Gb, 224 * Gb, 4, 0.6),
        Startup = new StartupReading(6, 4, 1 * Gb, TimeSpan.FromSeconds(32)),
        Internet = new InternetReading(false, 21),
        Programs = [App("chrome", 5, 2), App("Code", 2, 1)],
    };

    private static ProgramLoad App(string name, double cpu, double memoryGb = 0.2, bool canEnd = true) => new(name, name, cpu, (long)(memoryGb * Gb), canEnd);

    private static DiskStatus Part(DiskKind kind, int? celsius, bool failing = false) =>
        DiskStatus.From(Samples.Disk(kind), new DiskReading { TemperatureC = celsius, PowerOnHours = 900, PredictsFailure = failing });

    private static SlownessReason Only(SlownessReading reading) => Assert.Single(SlownessDiagnosis.From(reading).Reasons);

    [Fact]
    public void Calm_pc_has_no_reason_and_says_so()
    {
        var report = SlownessDiagnosis.From(Calm);

        Assert.Empty(report.Reasons);
        Assert.False(report.IsPartial);
        Assert.All(report.Checks, c => Assert.Equal(CheckState.Good, c.State));
        Assert.Equal("Não achei nada deixando o PC lento agora", SlownessText.Headline(report));
    }

    [Fact]
    public void Nothing_measured_gives_no_reason_and_never_says_all_is_well()
    {
        var report = SlownessDiagnosis.From(new SlownessReading());

        Assert.Empty(report.Reasons);
        Assert.True(report.IsEmpty);
        Assert.All(report.Checks, c => Assert.Equal(CheckState.NotMeasured, c.State));
        Assert.Equal("Não consegui medir agora", SlownessText.Headline(report));
        Assert.All(Enum.GetValues<SlownessArea>(), a => Assert.Equal("Não medido", SlownessText.Value(a, report.Reading)));
    }

    [Fact]
    public void Failing_windows_disk_comes_before_everything()
    {
        var reading = Calm with { Processor = new ProcessorReading(99), Programs = [App("render", 95)], Disk = Calm.Disk! with { Hardware = Part(DiskKind.Ssd, 40, failing: true) } };
        var main = SlownessDiagnosis.From(reading).Main;

        Assert.Equal((SlownessKind.DiskFailing, SlownessFix.SeeHardware), (main?.Kind, main?.Fix));
    }

    [Theory]
    [InlineData(DiskKind.Hdd, 90, 30.0, true)]
    [InlineData(DiskKind.Hdd, 5, 9.0, false)]
    [InlineData(DiskKind.Hdd, 90, 8.0, false)]
    [InlineData(DiskKind.Ssd, 90, 30.0, false)]
    [InlineData(DiskKind.Unknown, 90, 30.0, false)]
    public void Hard_disk_is_only_blamed_when_it_is_the_one_waiting(DiskKind kind, double active, double response, bool blamed)
    {
        var disk = Calm.Disk! with { ActivePercent = active, ResponseMs = response, Hardware = Part(kind, 38) };
        Assert.Equal(blamed, SlownessDiagnosis.From(Calm with { Disk = disk }).Reasons.Any(r => r.Kind == SlownessKind.DiskIsHard));
    }

    [Fact]
    public void Heat_counts_only_when_the_disk_tells_it()
    {
        Assert.Equal(SlownessKind.DiskHot, Only(Calm with { Disk = Calm.Disk! with { Hardware = Part(DiskKind.Ssd, 80) } }).Kind);
        Assert.Empty(SlownessDiagnosis.From(Calm with { Disk = Calm.Disk! with { Hardware = Part(DiskKind.Ssd, null) } }).Reasons);
    }

    [Fact]
    public void Disk_that_stops_answering_is_not_solved()
    {
        var before = SlownessDiagnosis.From(Calm with { Disk = Calm.Disk! with { Hardware = Part(DiskKind.Ssd, 80, failing: true) } });

        Assert.Equal(2, before.Reasons.Count);
        Assert.Empty(SlownessDiagnosis.From(Calm).SolvedSince(before));
    }

    [Fact]
    public void One_line_joins_the_number_and_its_meaning()
    {
        Assert.Equal("40% de uso médio", SlownessText.Line(SlownessArea.Processor, Calm with { Processor = new ProcessorReading(40) }));
        Assert.Equal("5 programas abrem com o Windows", SlownessText.Line(SlownessArea.Startup, Calm with { Startup = new StartupReading(5, 0, 0) }));
        Assert.Equal("Não medido, o Windows não informou", SlownessText.Line(SlownessArea.Internet, Calm with { Internet = null }));
    }

    [Fact]
    public void Missing_part_is_told_even_when_the_rest_is_fine()
    {
        var report = SlownessDiagnosis.From(Calm with { Disk = null });

        Assert.True(report.IsPartial);
        Assert.False(report.IsEmpty);
        Assert.Contains("faltou", SlownessText.Summary(report), StringComparison.Ordinal);
    }

    [Fact]
    public void Program_that_takes_the_processor_is_named_and_can_be_calmed_without_closing()
    {
        var reason = Only(Calm with { Processor = new ProcessorReading(92), Programs = [App("chrome", 6), App("render", 78)] });

        Assert.Equal(SlownessKind.ProcessorBusy, reason.Kind);
        Assert.True(reason.IsStrong);
        Assert.Equal("render", reason.Culprit?.Name);
        Assert.Equal((SlownessFix.LowerPriority, SlownessFix.EndProgram), (reason.Fix, reason.OtherFix));
    }

    [Fact]
    public void Program_already_with_low_priority_stops_being_the_strong_reason()
    {
        var reading = Calm with { Processor = new ProcessorReading(97), Programs = [App("render", 88) with { IsLowPriority = true }] };
        var reason = Only(reading);

        Assert.False(reason.IsStrong);
        Assert.Equal((SlownessFix.EndProgram, SlownessFix.None), (reason.Fix, reason.OtherFix));
        Assert.Contains("passam na frente", SlownessText.Explain(reason, reading), StringComparison.Ordinal);
    }

    [Fact]
    public void Many_small_programs_have_no_single_culprit()
    {
        var reason = Only(Calm with { Processor = new ProcessorReading(88), Programs = [App("a", 20), App("b", 19), App("c", 18), App("d", 17)] });

        Assert.Null(reason.Culprit);
        Assert.Equal(3, reason.Programs.Count);
        Assert.Equal(SlownessFix.SeeProcesses, reason.Fix);
    }

    [Fact]
    public void One_heavy_program_counts_even_with_room_in_the_total()
    {
        var reason = Only(Calm with { Processor = new ProcessorReading(38), Programs = [App("loop", 31)] });

        Assert.False(reason.IsStrong);
        Assert.Equal("loop", reason.Culprit?.Name);
    }

    [Theory]
    [InlineData("MsMpEng", false, "antivírus")]
    [InlineData("TiWorker", true, "atualizações")]
    public void Windows_own_work_is_explained_and_never_offered_to_close(string name, bool canEnd, string expected)
    {
        var reading = Calm with { Processor = new ProcessorReading(70), Programs = [App(name, 55, canEnd: canEnd)] };
        var reason = Only(reading);

        Assert.Equal((SlownessFix.None, SlownessFix.None), (reason.Fix, reason.OtherFix));
        Assert.Contains(expected, SlownessText.Title(reason, reading), StringComparison.Ordinal);
        Assert.Contains("esperar", SlownessText.Explain(reason, reading), StringComparison.Ordinal);
    }

    [Fact]
    public void Game_is_expected_to_use_a_lot()
    {
        var reading = Calm with { Processor = new ProcessorReading(75), Programs = [App("Game", 60)], Game = "game" };
        var reason = Only(reading);

        Assert.Equal(SlownessFix.SeeProcesses, reason.Fix);
        Assert.Contains("esperado", SlownessText.Explain(reason, reading), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(79.9, 9000, null)]
    [InlineData(82, 10, false)]
    [InlineData(82, 800, true)]
    [InlineData(93, null, true)]
    public void Memory_depends_on_use_and_on_the_disk_covering_for_it(double used, int? pages, bool? strong)
    {
        var report = SlownessDiagnosis.From(Calm with { Memory = new MemoryReading(used, 12 * Gb, 14 * Gb, pages) });

        Assert.Equal(strong, report.Main?.IsStrong);
    }

    [Fact]
    public void Memory_lists_only_programs_that_can_be_closed()
    {
        var reason = Only(Calm with
        {
            Memory = new MemoryReading(91, 13 * Gb, 14 * Gb),
            Programs = [App("System", 0, 5, canEnd: false), App("a", 0, 1), App("b", 0, 3), App("c", 0, 2), App("d", 0, 0.5)],
        });

        Assert.Equal(["b", "c", "a"], reason.Programs.Select(p => p.Name));
    }

    [Theory]
    [InlineData(97, 60.0, true)]
    [InlineData(97, 0.4, false)]
    [InlineData(97, null, true)]
    [InlineData(60, 40.0, false)]
    [InlineData(60, 1.0, null)]
    [InlineData(20, 90.0, null)]
    public void Busy_disk_is_only_strong_when_it_also_answers_slowly(double active, double? response, bool? strong)
    {
        var report = SlownessDiagnosis.From(Calm with { Disk = new DriveReading("C:", 90 * Gb, 224 * Gb, active, response) });

        Assert.Equal(strong, report.Main?.IsStrong);
    }

    [Fact]
    public void Disk_culprit_needs_a_large_share()
    {
        SlownessReason With(double share) => Only(Calm with { Disk = new DriveReading("C:", 90 * Gb, 224 * Gb, 95, 80, new DiskUser(App("sync", 1), share)) });

        Assert.Equal("sync", With(0.7).Culprit?.Name);
        Assert.Equal(SlownessFix.EndProgram, With(0.7).Fix);
        Assert.Null(With(0.2).Culprit);
        Assert.Equal(SlownessFix.SeeProcesses, With(0.2).Fix);
    }

    [Theory]
    [InlineData(8, 224, true)]
    [InlineData(18, 224, false)]
    [InlineData(40, 224, null)]
    [InlineData(80, 2000, null)]
    public void Free_space_matters_in_proportion_and_in_absolute(long free, long total, bool? strong)
    {
        var report = SlownessDiagnosis.From(Calm with { Disk = new DriveReading("C:", free * Gb, total * Gb, 4, 0.6) });

        Assert.Equal(strong, report.Main?.IsStrong);
    }

    [Fact]
    public void Slow_processor_only_counts_under_load()
    {
        Assert.Empty(SlownessDiagnosis.From(Calm with { Processor = new ProcessorReading(8, 30) }).Reasons);
        Assert.Equal(SlownessKind.ProcessorHeld, Only(Calm with { Processor = new ProcessorReading(55, 45) }).Kind);
    }

    [Fact]
    public void Power_saving_explains_a_slow_processor_instead_of_heat()
    {
        var reason = Only(Calm with { Processor = new ProcessorReading(55, 45, PowerLimit.SaverPlan) });

        Assert.Equal(SlownessKind.PowerSaving, reason.Kind);
        Assert.True(reason.IsStrong);
        Assert.Equal(SlownessFix.BalancedPower, reason.Fix);
    }

    [Theory]
    [InlineData(3, 200, 6, null)]
    [InlineData(9, 30, 1, null)]
    [InlineData(9, 75, 1, false)]
    [InlineData(9, 30, 3, false)]
    [InlineData(9, 150, 1, true)]
    public void Startup_needs_a_slow_boot_or_heavy_programs(int enabled, int bootSeconds, int memoryGb, bool? strong)
    {
        var report = SlownessDiagnosis.From(Calm with { Startup = new StartupReading(enabled, enabled, memoryGb * Gb, TimeSpan.FromSeconds(bootSeconds)) });

        Assert.Equal(strong, report.Main?.IsStrong);
    }

    [Fact]
    public void Strong_reasons_come_first_and_every_area_gets_a_state()
    {
        var report = SlownessDiagnosis.From(Calm with
        {
            Memory = new MemoryReading(89, 12 * Gb, 14 * Gb),
            Disk = new DriveReading("C:", 5 * Gb, 224 * Gb, 4, 0.6),
            Internet = null,
        });

        Assert.Equal([SlownessKind.DiskFull, SlownessKind.MemoryFull], report.Reasons.Select(r => r.Kind));
        Assert.Equal(
            [CheckState.Good, CheckState.Attention, CheckState.Problem, CheckState.Good, CheckState.NotMeasured],
            report.Checks.Select(c => c.State));
    }

    [Fact]
    public void Solved_reasons_need_a_new_measurement()
    {
        var before = SlownessDiagnosis.From(Calm with { Memory = new MemoryReading(95, 13 * Gb, 14 * Gb) });

        Assert.Equal(SlownessKind.MemoryFull, Assert.Single(SlownessDiagnosis.From(Calm).SolvedSince(before)).Kind);
        Assert.Empty(SlownessDiagnosis.From(Calm with { Memory = null }).SolvedSince(before));
        Assert.Empty(before.SolvedSince(before));
        Assert.Empty(before.SolvedSince(null));
    }

    [Fact]
    public void Every_reason_has_a_title_and_an_explanation_with_no_gaps()
    {
        var reading = new SlownessReading
        {
            Processor = new ProcessorReading(95, 45),
            Memory = new MemoryReading(94, 13 * Gb, 14 * Gb, 900),
            Disk = new DriveReading("C:", 5 * Gb, 224 * Gb, 99, 120, new DiskUser(App("sync", 3), 0.8), Part(DiskKind.Hdd, 61, failing: true)),
            Startup = new StartupReading(12, 9, 4 * Gb, TimeSpan.FromSeconds(132)),
            Internet = new InternetReading(false, 180, true),
            Programs = [App("render", 80), App("sync", 3)],
        };
        SlownessReport[] reports =
        [
            SlownessDiagnosis.From(reading),
            SlownessDiagnosis.From(reading with { Processor = new ProcessorReading(60, 50, PowerLimit.BatterySaver), Internet = new InternetReading(true) }),
        ];

        Assert.Equal(Enum.GetValues<SlownessKind>().Order(), reports.SelectMany(r => r.Reasons).Select(r => r.Kind).Distinct().Order());
        foreach (var (report, reason) in reports.SelectMany(r => r.Reasons.Select(x => (r, x))))
        {
            var text = SlownessText.Title(reason, report.Reading) + SlownessText.Explain(reason, report.Reading);
            text += SlownessText.Solved(reason, report.Reading, reading);
            Assert.DoesNotContain("–", text, StringComparison.Ordinal);
            Assert.DoesNotContain("  ", text, StringComparison.Ordinal);
            Assert.All(reason.Programs, p => Assert.NotEmpty(SlownessText.Load(reason, p)));
        }
    }

    [Fact]
    public void Average_smooths_spikes_and_keeps_only_programs_still_open()
    {
        AppUsage Usage(string name, double cpu) => new(name, null, 1, 100, cpu);
        var average = new LoadAverage();
        average.Add(100, [Usage("a", 90), Usage("gone", 10)]);
        average.Add(20, [Usage("A", 10)]);
        average.Add(30, [Usage("a", 20), Usage("new", 6)]);

        Assert.Equal(50, average.CpuPercent, 3);
        var programs = average.Programs();
        Assert.Equal(["a", "new"], programs.Select(p => p.Name));
        Assert.Equal(40, programs[0].CpuPercent, 3);
        Assert.Equal(2, programs[1].CpuPercent, 3);
        Assert.Empty(new LoadAverage().Programs());
    }
}
