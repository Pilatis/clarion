using System.Diagnostics;
using System.Management;
using System.Windows.Threading;
using Clarion.App.Services.Slowness;
using Clarion.Core.Slowness;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace Clarion.Windows.Tests;

/// <summary>Confere o que "Por que meu PC está lento?" mede, com o Windows de verdade e referências de fora do Clarion.</summary>
public class SlownessNumbersTests(ITestOutputHelper output)
{
    private static readonly string s_drive = Path.GetPathRoot(Path.GetTempPath())!.TrimEnd('\\');

    [Fact]
    public async Task Disk_activity_matches_the_raw_windows_count_for_the_same_seconds()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(9));
        var writing = Task.Run(() => WriteUntil(stop.Token));
        RawIdle();

        var before = RawIdle();
        using var counters = WindowsCounters.Start(s_drive);
        Assert.NotNull(counters);
        await Task.Delay(TimeSpan.FromSeconds(6));
        counters.Finish();
        var after = RawIdle();
        await writing;

        var idle = counters.Read(WindowsCounter.DiskIdle);
        var windows = 100.0 * (after.Idle - before.Idle) / (after.Time - before.Time);
        output.WriteLine($"livre: Clarion {idle:0.00}%, Windows {windows:0.00}%");
        output.WriteLine($"resposta {counters.Read(WindowsCounter.DiskResponse) * 1000:0.00} ms; páginas {counters.Read(WindowsCounter.PagesInput):0.0}/s; velocidade {counters.Read(WindowsCounter.ProcessorSpeed):0.0}%");

        Assert.NotNull(idle);
        Assert.InRange(idle.Value, windows - 5, windows + 5);
        Assert.InRange(counters.Read(WindowsCounter.DiskResponse)!.Value, 0.000001, 1);
        Assert.NotNull(counters.Read(WindowsCounter.PagesInput));
        Assert.InRange(counters.Read(WindowsCounter.ProcessorSpeed)!.Value, 1, 1000);
    }

    [Fact]
    public async Task The_program_writing_to_the_disk_is_the_one_blamed()
    {
        using var users = DiskUsers.Start(s_drive);
        Assert.NotNull(users);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await Task.Run(() => WriteUntil(stop.Token));
        await Task.Delay(1500);

        var top = users.Top();
        output.WriteLine($"{top}");
        using var me = Process.GetCurrentProcess();
        Assert.Equal(me.ProcessName, top?.Name);
        Assert.InRange(top!.Value.Share, 0.5, 1);
    }

    [Fact]
    public void Boot_time_comes_from_the_windows_record()
    {
        const string Xml = """
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event"><System><EventID>100</EventID></System>
            <EventData><Data Name="BootTsVersion">2</Data><Data Name="BootTime">48213</Data><Data Name="MainPathBootTime">21013</Data></EventData></Event>
            """;
        Assert.Equal(TimeSpan.FromMilliseconds(48213), BootRecord.Parse(Xml));
        output.WriteLine($"neste Windows: {BootRecord.Last(DateTime.Now)}");
    }

    [Fact]
    public void Whole_measurement_fills_every_part_and_the_program_load_is_right()
    {
        using var stop = new CancellationTokenSource();
        var busy = new Thread(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                Thread.SpinWait(1000);
            }
        });
        busy.Start();
        SlownessReading? reading = null;
        double used = 0;
        OnScreenThread(async () =>
        {
            await using var services = App.App.ConfigureServices();
            using var me = Process.GetCurrentProcess();
            var clock = Stopwatch.StartNew();
            var before = me.TotalProcessorTime;
            reading = await services.GetRequiredService<ISlownessProbe>().MeasureAsync(new Progress<SlownessReading>(), CancellationToken.None);
            me.Refresh();
            used = 100 * (me.TotalProcessorTime - before) / clock.Elapsed / Environment.ProcessorCount;
        });
        stop.Cancel();
        busy.Join();

        var report = SlownessDiagnosis.From(reading!);
        output.WriteLine($"{SlownessText.Headline(report)}. {SlownessText.Summary(report)}");
        foreach (var check in report.Checks)
        {
            output.WriteLine($"{SlownessText.AreaName(check.Area)}: {SlownessText.Line(check.Area, reading!)} ({check.State})");
        }

        using var current = Process.GetCurrentProcess();
        var mine = Assert.Single(reading!.Programs, p => p.Name == current.ProcessName);
        output.WriteLine($"peça: {reading.Disk?.Hardware?.Disk}");
        output.WriteLine($"este programa: Clarion {mine.CpuPercent:0.00}%, Windows {used:0.00}%");
        Assert.InRange(mine.CpuPercent, used - 5, used + 5);
        Assert.InRange(reading.Processor!.UsedPercent, mine.CpuPercent - 1, 100);
        Assert.NotNull(reading.Processor.SpeedPercent);
        Assert.NotNull(reading.Memory?.PagesPerSecond);
        Assert.NotNull(reading.Disk?.ActivePercent);
        Assert.NotNull(reading.Disk.Hardware);
        Assert.NotNull(reading.Startup);
    }

    /// <summary>A leitura dos programas anda no tempo da tela, então o teste faz o papel dela.</summary>
    private static void OnScreenThread(Func<Task> work)
    {
        Exception? failure = null;
        var screen = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.BeginInvoke(async () =>
            {
                try
                {
                    await work();
                }
                catch (Exception error)
                {
                    failure = error;
                }

                dispatcher.InvokeShutdown();
            });
            Dispatcher.Run();
        });
        screen.SetApartmentState(ApartmentState.STA);
        screen.Start();
        Assert.True(screen.Join(TimeSpan.FromMinutes(2)), "A medição não terminou.");
        Assert.True(failure is null, failure?.ToString());
    }

    private static void WriteUntil(CancellationToken token)
    {
        var path = Path.GetTempFileName();
        try
        {
            var block = new byte[1 << 20];
            using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.WriteThrough);
            while (!token.IsCancellationRequested)
            {
                file.Position = file.Position >= 256L << 20 ? 0 : file.Position;
                file.Write(block);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>O tempo parado do disco e o relógio, como o Windows guarda, sem conta nenhuma (WMI, unidades de 100 ns).</summary>
    private static (ulong Idle, ulong Time) RawIdle()
    {
        using var search = new ManagementObjectSearcher(
            $"SELECT PercentIdleTime, Timestamp_Sys100NS FROM Win32_PerfRawData_PerfDisk_LogicalDisk WHERE Name = '{s_drive}'");
        using var disk = search.Get().Cast<ManagementObject>().Single();
        return ((ulong)disk["PercentIdleTime"], (ulong)disk["Timestamp_Sys100NS"]);
    }
}
