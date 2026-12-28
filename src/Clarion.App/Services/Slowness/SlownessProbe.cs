using Clarion.App.Services.Connection;
using Clarion.App.Services.Hardware;
using Clarion.Core.Hardware;
using Clarion.Core.Memory;
using Clarion.Core.Network;
using Clarion.Core.Platform;
using Clarion.Core.Processes;
using Clarion.Core.Slowness;
using Clarion.Core.Startup;

namespace Clarion.App.Services.Slowness;

/// <summary>Mede o que pode deixar o PC lento.</summary>
public interface ISlownessProbe
{
    /// <summary>
    /// Mede por alguns segundos. O andamento traz o que já se sabe, para a tela acompanhar.
    /// Precisa ser chamado pela tela, porque a leitura dos programas anda no tempo dela.
    /// </summary>
    Task<SlownessReading> MeasureAsync(IProgress<SlownessReading> progress, CancellationToken token);
}

/// <summary>
/// Junta o que o Clarion já acompanha (programas, memória, inicialização e internet) com o que só
/// interessa nesta hora: a atividade do disco, a velocidade do processador e o tempo para ligar.
/// </summary>
public sealed class SlownessProbe(
    UsageService usage, IMemoryInfo memory, IStartupPrograms startup, IProcessActions actions, ConnectionMonitor connection, ConnectionStore history,
    HardwareMonitor hardware, IKnownFolders folders, AppIconService names, TimeProvider time) : ISlownessProbe
{
    /// <summary>Leituras de 2 em 2 segundos: 10 segundos separam um pico de algo que continua.</summary>
    public const int Samples = 5;

    /// <summary>Se o Windows travar a leitura, responde com o que deu para medir.</summary>
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(30);

    /// <summary>A leitura da peça corre junto com a medição; depois dela, espera só mais isto.</summary>
    private static readonly TimeSpan s_partPatience = TimeSpan.FromSeconds(3);

    private readonly string _drive = (Path.GetPathRoot(folders.WindowsDirectory) ?? @"C:\").TrimEnd('\\');

    public async Task<SlownessReading> MeasureAsync(IProgress<SlownessReading> progress, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var known = new SlownessReading { Internet = ReadInternet() };
        progress.Report(known);

        var starting = Task.Run(() => (Programs: startup.List(), Boot: BootRecord.Last(time.GetLocalNow().DateTime)), token);
        var part = hardware.RefreshAsync();
        var (counters, users) = await Task.Run(() => (WindowsCounters.Start(_drive), DiskUsers.Start(_drive)), CancellationToken.None);
        using (counters)
        using (users)
        {
            var average = await FollowAsync(
                now => progress.Report(known with { Processor = now.Count == 0 ? null : new ProcessorReading(now.CpuPercent), Memory = ReadMemory(null) }), token);
            var (entries, boot) = await starting;
            var status = await WindowsDiskAsync(part, token);
            return await Task.Run(
                () =>
                {
                    counters?.Finish();
                    var apps = average.Programs();
                    var programs = Describe(apps);
                    return known with
                    {
                        Processor = average.Count == 0 ? null : new ProcessorReading(average.CpuPercent, counters?.Read(WindowsCounter.ProcessorSpeed), PowerPlan.Limit()),
                        Memory = ReadMemory(counters?.Read(WindowsCounter.PagesInput)),
                        Disk = ReadDisk(counters, users, programs, status),
                        Startup = ReadStartup(entries, apps, boot),
                        Programs = programs,
                        Game = connection.Game,
                    };
                },
                token);
        }
    }

    /// <summary>Acompanha os programas até juntar as leituras. Devolve o que tiver se o Windows demorar demais.</summary>
    private async Task<LoadAverage> FollowAsync(Action<LoadAverage> sampled, CancellationToken token)
    {
        var average = new LoadAverage();
        var finished = new TaskCompletionSource();
        var first = true;
        void OnUpdated(object? sender, UsageSnapshot snapshot)
        {
            // A primeira leitura conta desde a última vez que alguém mediu, que pode ser horas atrás.
            if (first)
            {
                first = false;
                return;
            }

            if (average.Count < Samples)
            {
                average.Add(snapshot.CpuPercent, snapshot.Apps);
                sampled(average);
            }

            if (average.Count == Samples)
            {
                finished.TrySetResult();
            }
        }

        usage.Updated += OnUpdated;
        usage.Start();
        try
        {
            await finished.Task.WaitAsync(s_patience, time, token);
        }
        catch (TimeoutException)
        {
            // Segue com as leituras que chegaram.
        }
        finally
        {
            usage.Updated -= OnUpdated;
            usage.Stop();
        }

        return average;
    }

    /// <summary>Só quem pode aparecer na resposta precisa da prioridade, que custa abrir cada processo.</summary>
    private List<ProgramLoad> Describe(IReadOnlyList<AppUsage> apps)
    {
        var busy = apps.Where(a => a.CpuPercent >= 5).Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return
        [
            .. apps.Select(a => new ProgramLoad(
                a.Name, names.GetDisplayName(a.Name, a.Path), a.CpuPercent, a.WorkingSetBytes, actions.CanEnd(a.Name), busy.Contains(a.Name) && actions.HasLowPriority(a.Name), a.Path)),
        ];
    }

    private MemoryReading? ReadMemory(double? pagesPerSecond)
    {
        var (total, available) = memory.Read();
        return total == 0 ? null : new MemoryReading(100.0 * (total - available) / total, (long)(total - available), (long)total, pagesPerSecond);
    }

    private DriveReading? ReadDisk(WindowsCounters? counters, DiskUsers? users, List<ProgramLoad> programs, DiskStatus? status)
    {
        try
        {
            var drive = new DriveInfo(_drive);
            var top = users?.Top();
            var program = top is null ? null : programs.Find(p => string.Equals(p.Name, top.Value.Name, StringComparison.OrdinalIgnoreCase));
            return new DriveReading(
                _drive,
                drive.AvailableFreeSpace,
                drive.TotalSize,
                counters?.Read(WindowsCounter.DiskIdle) is { } idle ? Math.Clamp(100 - idle, 0, 100) : null,
                counters?.Read(WindowsCounter.DiskResponse) * 1000,
                program is null ? null : new DiskUser(program, top!.Value.Share),
                status);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A peça onde fica o Windows. Se a leitura nova demorar ou falhar, vale a última do acompanhamento.</summary>
    private async Task<DiskStatus?> WindowsDiskAsync(Task reading, CancellationToken token)
    {
        await Task.WhenAny(reading, Task.Delay(s_partPatience, time, token));
        token.ThrowIfCancellationRequested();
        return hardware.Current.Disks.FirstOrDefault(d => d.Disk.Letters.Contains(_drive, StringComparer.OrdinalIgnoreCase));
    }

    private static StartupReading ReadStartup(IReadOnlyList<StartupEntry> entries, IReadOnlyList<AppUsage> apps, TimeSpan? boot)
    {
        var paths = entries.Where(e => e.IsEnabled).Select(e => e.ExecutablePath).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var open = apps.Where(a => a.Path is not null && paths.Contains(a.Path)).ToList();
        return new StartupReading(entries.Count(e => e.IsEnabled), open.Count, open.Sum(a => a.WorkingSetBytes), boot);
    }

    /// <summary>O que a página Conexão já mede: a hora atual ou, se ela mal começou, junto com a anterior.</summary>
    private InternetReading? ReadInternet()
    {
        if (connection.IsDown)
        {
            return new InternetReading(IsDown: true);
        }

        var hours = history.Current.LastDay(time.GetLocalNow()).TakeLast(2).Select(h => h.Reading).ToList();
        var recent = hours[^1] is { HasEnough: true } current ? current : HourReading.Combine(default, hours);
        return recent switch
        {
            null => null,
            { Samples: > 0 } => new InternetReading(IsDown: false, recent.AveragePing, recent.Unstable),
            { Covered.Ticks: > 0 } => new InternetReading(IsDown: false),
            _ => null,
        };
    }
}
