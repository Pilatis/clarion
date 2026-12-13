using Limpador.Core.Memory;
using Limpador.Core.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace Limpador.Core.Tests.Memory;

public class MemoryCleanerTests
{
    private const ulong Gb = 1024UL * 1024 * 1024;

    [Fact]
    public async Task Mede_o_que_foi_liberado_de_verdade()
    {
        var memory = new FakeMemoryInfo { Total = 16 * Gb, Available = 2 * Gb };
        var optimizer = new FakeMemoryOptimizer(memory, freesBytes: 3 * Gb);
        using var cleaner = new MemoryCleaner(memory, optimizer, new FakeTimeProvider());

        var result = await cleaner.CleanAsync(MemoryCleanTargets.WorkingSets, [], AutoCleanReason.Manual);

        Assert.NotNull(result);
        Assert.Equal(3 * Gb, result.FreedBytes);
        Assert.Equal(MemoryCleanTargets.WorkingSets, optimizer.LastTargets);
        Assert.NotNull(cleaner.LastCleanAt);
    }

    [Fact]
    public async Task Limpeza_automatica_dispara_ao_passar_do_limite()
    {
        var time = new FakeTimeProvider();
        var memory = new FakeMemoryInfo { Total = 10 * Gb, Available = 5 * Gb };
        var optimizer = new FakeMemoryOptimizer(memory, freesBytes: 2 * Gb);
        using var cleaner = new MemoryCleaner(memory, optimizer, time);
        using var monitor = new MemoryMonitor(memory, time, TimeSpan.FromSeconds(1));
        using var service = new AutoCleanService(monitor, cleaner, time)
        {
            Policy = new AutoCleanPolicy { ThresholdEnabled = true, ThresholdPercent = 80 },
        };
        MemoryCleanResult? cleaned = null;
        service.Cleaned += (_, r) => cleaned = r;

        monitor.Sample();
        Assert.Equal(0, optimizer.Calls);

        memory.Available = 1 * Gb; // 90% em uso
        monitor.Sample();
        await service.PendingClean!;

        Assert.Equal(1, optimizer.Calls);
        Assert.Equal(AutoCleanReason.Threshold, cleaned!.Reason);
    }
}
