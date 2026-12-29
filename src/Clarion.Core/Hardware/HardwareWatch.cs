namespace Clarion.Core.Hardware;

/// <summary>Um aviso para mostrar pela bandeja.</summary>
public sealed record HardwareAlert(string Title, string Message, PartState State);

/// <summary>
/// Decide quando avisar sobre um disco ou o processador. Cada problema é avisado uma vez; volta a avisar se piorar.
/// Calor só conta quando dura, porque uma cópia grande esquenta qualquer disco por um instante.
/// </summary>
public static class HardwareWatch
{
    public static readonly TimeSpan HotSustain = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan HotCooldown = TimeSpan.FromHours(12);

    /// <summary>Compara a leitura com o que a pessoa já sabe. Devolve os avisos e o que lembrar.</summary>
    public static (IReadOnlyList<HardwareAlert> Alerts, IReadOnlyList<ToldDisk> Told) Check(IReadOnlyList<ToldDisk> told, HardwareSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(told);
        ArgumentNullException.ThrowIfNull(snapshot);
        var alerts = new List<HardwareAlert>();
        var known = told.ToDictionary(t => t.Key);
        foreach (var status in snapshot.Disks.Where(d => !d.Asleep))
        {
            var memory = known.GetValueOrDefault(status.Disk.Key) ?? new ToldDisk(status.Disk.Key);
            memory = CheckHeat(memory, status, snapshot.When, alerts);
            known[status.Disk.Key] = CheckIssues(memory, status, alerts);
        }

        if (snapshot.Processor is { IsHotForLong: true, TemperatureC: { } celsius })
        {
            var memory = known.GetValueOrDefault(HardwareHistory.ProcessorKey) ?? new ToldDisk(HardwareHistory.ProcessorKey);
            if (memory.HotToldAt is not { } last || snapshot.When - last >= HotCooldown)
            {
                alerts.Add(new HardwareAlert("O processador está quente demais",
                    $"Está em {HardwareText.Degrees(celsius)} há mais de {ProcessorStatus.HotSustain.TotalMinutes:0} minutos. Veja se as ventoinhas giram e se a entrada de ar está livre.", PartState.Attention));
                known[memory.Key] = memory with { HotToldAt = snapshot.When };
            }
        }

        return (alerts, [.. known.Values]);
    }

    private static ToldDisk CheckIssues(ToldDisk memory, DiskStatus status, List<HardwareAlert> alerts)
    {
        var lasting = status.Verdict.Issues.Where(i => i != DiskIssue.Hot).ToList();
        var errors = status.Reading is { } reading ? HardwareHistory.Errors(reading) ?? memory.Errors : memory.Errors;
        if (lasting.Count == 0)
        {
            return memory;
        }

        var isNew = lasting.Exists(i => !memory.Issues.Contains(i));
        var isWorse = errors > memory.Errors && lasting.Exists(i => i is DiskIssue.BadSectors or DiskIssue.MediaErrors or DiskIssue.Reallocated);
        if (!isNew && !isWorse)
        {
            return memory;
        }

        var name = HardwareText.Place(status.Disk);
        alerts.Add(status.Verdict.State == PartState.Critical
            ? new HardwareAlert($"{name} pode parar de funcionar", "Copie o que é importante hoje. Clique para ver o que fazer.", PartState.Critical)
            : new HardwareAlert($"{name} precisa de atenção", HardwareText.Explain(status, brief: true) + " Clique para ver.", PartState.Attention));

        // O que já foi avisado continua lembrado mesmo que suma por um tempo, para não piscar aviso.
        return memory with { Issues = [.. memory.Issues.Union(lasting)], Errors = Math.Max(errors, memory.Errors) };
    }

    private static ToldDisk CheckHeat(ToldDisk memory, DiskStatus status, DateTimeOffset now, List<HardwareAlert> alerts)
    {
        if (!status.Verdict.Issues.Contains(DiskIssue.Hot))
        {
            return memory.HotSince is null ? memory : memory with { HotSince = null };
        }

        var since = memory.HotSince ?? now;
        memory = memory with { HotSince = since };
        if (now - since < HotSustain || now - memory.HotToldAt < HotCooldown)
        {
            return memory;
        }

        var heat = status.Reading?.TemperatureC is { } celsius ? $"Está em {HardwareText.Degrees(celsius)} há mais de {HotSustain.TotalMinutes:0} minutos." : "Ele mesmo avisou que passou do limite.";
        alerts.Add(new HardwareAlert($"{HardwareText.Place(status.Disk)} está quente demais", heat + " Veja se a entrada de ar está livre.", PartState.Attention));
        return memory with { HotToldAt = now };
    }
}
