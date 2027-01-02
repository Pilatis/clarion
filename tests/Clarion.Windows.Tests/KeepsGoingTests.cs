using System.Reflection;
using Clarion.App.Services;
using Clarion.App.Services.Connection;
using Clarion.App.Services.Hardware;
using Clarion.Core.Hardware;
using Clarion.Core.Network;
using Clarion.Core.Settings;

namespace Clarion.Windows.Tests;

/// <summary>O que roda o dia todo precisa sobreviver a uma leitura que falha.</summary>
public sealed class KeepsGoingTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("clarion-vigias").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task Connection_watch_survives_a_broken_look()
    {
        using var settings = new SettingsService(new MemoryStore(), TimeProvider.System);
        var looks = 0;
        var probe = Fake<IConnectionProbe>.With(nameof(IConnectionProbe.GlanceAsync), () =>
            ++looks == 1
                ? throw new InvalidOperationException("o Wi-Fi respondeu algo inesperado")
                : Task.FromResult(new ConnectionGlance(DateTimeOffset.Now, LinkUp: true, IsWifi: true, RouterReplied: true, Online: true, PingMs: 20)));
        using var monitor = new ConnectionMonitor(probe, Fake<IStablePing>.Silent(), new ConnectionStore(Path.Combine(_folder, "conexao.json")), settings, TimeProvider.System)
        {
            IsWatched = true,
        };
        var failed = new TaskCompletionSource<Exception>();
        var glanced = new TaskCompletionSource();
        monitor.Failed += (_, error) => failed.TrySetResult(error);
        monitor.Glanced += (_, _) => glanced.TrySetResult();

        monitor.Start();

        Assert.IsType<InvalidOperationException>(await failed.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        await glanced.Task.WaitAsync(TimeSpan.FromSeconds(15));
    }

    [Fact]
    public async Task A_broken_sensor_does_not_leave_the_disks_unwatched()
    {
        using var settings = new SettingsService(new MemoryStore(), TimeProvider.System);
        var probe = Fake<IHardwareProbe>.With(nameof(IHardwareProbe.ReadProcessor), () => throw new InvalidOperationException("sensor desconhecido"));
        ((Fake<IHardwareProbe>)(object)probe).Answers[nameof(IHardwareProbe.ReadSignals)] = () => SystemSignals.Unavailable;
        ((Fake<IHardwareProbe>)(object)probe).Answers[nameof(IHardwareProbe.ListDisks)] = () => new List<DiskIdentity>();
        ((Fake<IHardwareProbe>)(object)probe).Answers[nameof(IHardwareProbe.ReadGpus)] = () => new List<GpuStatus>();
        using var monitor = new HardwareMonitor(probe, new HardwareStore(Path.Combine(_folder, "saude.json")), settings, TimeProvider.System);
        var failures = 0;
        monitor.Failed += (_, _) => failures++;

        await monitor.RefreshAsync();
        await monitor.RefreshAsync();

        Assert.True(monitor.Current.HasData);
        Assert.Equal(ProcessorHeatState.Silent, monitor.Current.Processor?.Heat);
        Assert.Equal(1, failures);
    }

    [Fact]
    public async Task Settings_keep_the_choice_when_the_disk_refuses_and_write_once_per_drag()
    {
        var store = new MemoryStore { Refuse = true };
        var changes = 0;
        using (var settings = new SettingsService(store, TimeProvider.System))
        {
            settings.Changed += (_, _) => changes++;
            for (var i = 50; i < 90; i++)
            {
                settings.Update(s => s with { ThresholdPercent = i });
            }

            await Task.Delay(1000);
            Assert.Equal(89, settings.Current.ThresholdPercent);
            Assert.Equal(40, changes);
            Assert.Equal(1, store.Attempts);
            store.Refuse = false;
        }

        // Ao fechar, o que ficou pendente é gravado.
        Assert.Equal(89, store.Saved!.ThresholdPercent);
    }

    private sealed class MemoryStore : ISettingsStore
    {
        public bool Refuse { get; set; }

        public int Attempts { get; private set; }

        public AppSettings? Saved { get; private set; }

        public AppSettings Load() => new();

        public void Save(AppSettings settings)
        {
            Attempts++;
            Saved = Refuse ? throw new IOException("disco cheio") : settings;
        }
    }
}

/// <summary>Um objeto de mentira: responde o que foi combinado e, no resto, o vazio do tipo.</summary>
public class Fake<T> : DispatchProxy
    where T : class
{
    internal Dictionary<string, Func<object?>> Answers { get; } = [];

    internal static T Silent() => Create<T, Fake<T>>();

    internal static T With(string method, Func<object?> answer)
    {
        var fake = Silent();
        ((Fake<T>)(object)fake).Answers[method] = answer;
        return fake;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (Answers.TryGetValue(targetMethod!.Name, out var answer))
        {
            return answer();
        }

        var type = targetMethod.ReturnType;
        return type.IsValueType && type != typeof(void) ? Activator.CreateInstance(type) : null;
    }
}
