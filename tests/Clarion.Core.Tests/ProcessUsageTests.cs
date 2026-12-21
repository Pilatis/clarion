using Clarion.Core.Processes;
using Microsoft.Extensions.Time.Testing;

namespace Clarion.Core.Tests;

public class ProcessUsageTests
{
    private const long Mb = 1024 * 1024;

    private sealed class FakeProcessSource : IProcessSource
    {
        public List<ProcessSample> Processes { get; } = [];

        public IReadOnlyList<ProcessSample> Capture() => [.. Processes];
    }

    private sealed class FakeCpuTimes : ICpuTimesSource
    {
        public CpuTimes Next { get; set; }

        public CpuTimes Read() => Next;
    }

    private static ProcessSample P(int id, string name, long mb, double cpuSeconds = 0, string? path = null) =>
        new(id, name, mb * Mb, TimeSpan.FromSeconds(cpuSeconds), path);

    [Fact]
    public void Groups_processes_with_the_same_name_and_sorts_by_memory()
    {
        var source = new FakeProcessSource();
        source.Processes.AddRange([P(1, "chrome", 300), P(2, "chrome", 200), P(3, "Code", 400), P(4, "CHROME", 100)]);
        var tracker = new ProcessUsageTracker(source, new FakeTimeProvider(), processorCount: 4);

        var usage = tracker.Sample();

        Assert.Equal(["chrome", "Code"], usage.Select(u => u.Name));
        Assert.Equal(3, usage[0].ProcessCount);
        Assert.Equal(600 * Mb, usage[0].WorkingSetBytes);
        Assert.Equal(4, tracker.LastProcessCount);
    }

    [Fact]
    public void First_sample_reports_no_cpu()
    {
        var source = new FakeProcessSource();
        source.Processes.Add(P(1, "game", 100, cpuSeconds: 50));
        var tracker = new ProcessUsageTracker(source, new FakeTimeProvider(), processorCount: 2);

        Assert.Equal(0, tracker.Sample()[0].CpuPercent);
    }

    [Fact]
    public void Cpu_is_processor_time_over_elapsed_time_and_cores()
    {
        var time = new FakeTimeProvider();
        var source = new FakeProcessSource();
        source.Processes.Add(P(1, "game", 100, cpuSeconds: 10));
        var tracker = new ProcessUsageTracker(source, time, processorCount: 4);
        tracker.Sample();

        // Em 2 s com 4 núcleos cabem 8 s de CPU; o jogo usou 2 s, então 25%.
        time.Advance(TimeSpan.FromSeconds(2));
        source.Processes[0] = P(1, "game", 100, cpuSeconds: 12);

        Assert.Equal(25, tracker.Sample()[0].CpuPercent, 3);
    }

    [Fact]
    public void Unreadable_cpu_is_marked_unknown_instead_of_zero()
    {
        var time = new FakeTimeProvider();
        var source = new FakeProcessSource();
        source.Processes.Add(new ProcessSample(3, "guarded", 10 * Mb, null, null));
        source.Processes.Add(P(4, "open", 10, cpuSeconds: 1));
        var tracker = new ProcessUsageTracker(source, time, processorCount: 1);
        tracker.Sample();
        time.Advance(TimeSpan.FromSeconds(1));

        var usage = tracker.Sample();
        Assert.False(usage.Single(u => u.Name == "guarded").CpuKnown);
        Assert.True(usage.Single(u => u.Name == "open").CpuKnown);
    }

    [Fact]
    public void Reused_process_id_with_another_name_starts_from_zero()
    {
        var time = new FakeTimeProvider();
        var source = new FakeProcessSource();
        source.Processes.Add(P(7, "old", 10, cpuSeconds: 1));
        var tracker = new ProcessUsageTracker(source, time, processorCount: 1);
        tracker.Sample();

        time.Advance(TimeSpan.FromSeconds(1));
        source.Processes[0] = P(7, "new", 10, cpuSeconds: 500);

        Assert.Equal(0, tracker.Sample().Single().CpuPercent);
    }

    [Fact]
    public void Idle_process_is_left_out_and_path_comes_from_any_readable_process()
    {
        var source = new FakeProcessSource();
        source.Processes.AddRange([P(0, "Idle", 0), P(5, "app", 10), P(6, "app", 10, path: @"C:\App\app.exe")]);
        var tracker = new ProcessUsageTracker(source, new FakeTimeProvider(), processorCount: 1);

        var usage = tracker.Sample();

        Assert.Equal(@"C:\App\app.exe", usage.Single().Path);
    }

    [Fact]
    public void Cpu_meter_reports_busy_share_of_total_time()
    {
        var times = new FakeCpuTimes { Next = new CpuTimes(Idle: 100, Kernel: 150, User: 50) };
        var meter = new CpuMeter(times);
        Assert.Equal(0, meter.Sample());

        // 100 de tempo novo no total (kernel 60 + user 40), 70 ocioso: 30% ocupado.
        times.Next = new CpuTimes(Idle: 170, Kernel: 210, User: 90);

        Assert.Equal(30, meter.Sample(), 3);
    }
}

public class SystemProcessesTests
{
    [Theory]
    [InlineData("csrss")]
    [InlineData("LSASS")]
    [InlineData("explorer")]
    [InlineData("svchost")]
    public void Essential_windows_processes_are_protected(string name) => Assert.True(SystemProcesses.IsProtected(name));

    [Theory]
    [InlineData("chrome")]
    [InlineData("Code")]
    [InlineData("Discord")]
    public void User_programs_are_not_protected(string name) => Assert.False(SystemProcesses.IsProtected(name));
}
