using Limpador.Core.Memory;
using Limpador.Core.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace Limpador.Core.Tests.Memory;

public class MemoryMonitorTests
{
    [Fact]
    public void Le_a_cada_intervalo_e_guarda_o_historico_limitado()
    {
        var time = new FakeTimeProvider();
        using var monitor = new MemoryMonitor(new FakeMemoryInfo(), time, TimeSpan.FromSeconds(1), historySize: 3);
        var samples = 0;
        monitor.SampleTaken += (_, _) => samples++;

        monitor.Start();
        time.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(6, samples);
        Assert.Equal(3, monitor.History.Count);
        Assert.Equal(time.GetUtcNow(), monitor.Latest!.Value.Timestamp);
    }

    [Fact]
    public void Para_de_ler_depois_de_parar()
    {
        var time = new FakeTimeProvider();
        using var monitor = new MemoryMonitor(new FakeMemoryInfo(), time, TimeSpan.FromSeconds(1));
        monitor.Start();
        monitor.Stop();
        var countAfterStop = monitor.History.Count;

        time.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(countAfterStop, monitor.History.Count);
        Assert.False(monitor.IsRunning);
    }

    [Fact]
    public void Calcula_porcentagem_de_uso()
    {
        var snapshot = new MemorySnapshot(DateTimeOffset.UnixEpoch, 1000, 250);

        Assert.Equal(75, snapshot.UsedPercent, precision: 3);
        Assert.Equal(750UL, snapshot.UsedBytes);
    }
}
