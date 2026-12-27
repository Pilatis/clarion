using Clarion.Core.Network;

namespace Clarion.App.Services.Connection;

/// <summary>Passos do reparo.</summary>
public enum RepairStep
{
    Clean,
    Renew,
    Restart,
    Check,
}

/// <summary>Como o reparo terminou.</summary>
/// <param name="Online">A internet está funcionando.</param>
/// <param name="WasOnline">Já funcionava antes do reparo.</param>
/// <param name="Elapsed">Quanto tempo levou.</param>
public sealed record RepairResult(bool Online, bool WasOnline, TimeSpan Elapsed);

/// <summary>Reparo rápido: tenta do mais leve para o mais forte e para assim que a internet volta.</summary>
public sealed class ConnectionRepair(IConnectionProbe probe, INetworkChanges changes, ConnectionMonitor monitor, ConnectionStore store, TimeProvider time)
{
    public async Task<RepairResult> RunAsync(IProgress<RepairStep>? progress, CancellationToken cancellation)
    {
        using var hold = monitor.Hold();
        var started = time.GetTimestamp();
        var adapter = probe.FindAdapter();
        var wasOnline = await WorksAsync(adapter, cancellation).ConfigureAwait(false);

        progress?.Report(RepairStep.Clean);
        changes.FlushDns();
        if (!wasOnline && await RestoreDnsAsync(cancellation).ConfigureAwait(false) && await WorksAsync(probe.FindAdapter(), cancellation).ConfigureAwait(false))
        {
            return Finish(online: true);
        }

        if (adapter is not null)
        {
            progress?.Report(RepairStep.Renew);
            await changes.RenewAddressAsync(adapter, cancellation).ConfigureAwait(false);
            if (!wasOnline && await WorksAsync(probe.FindAdapter(), cancellation).ConfigureAwait(false))
            {
                return Finish(online: true);
            }
        }

        // Sem rede não dá para achar o adaptador pelo roteador: usa o último em que o Wi-Fi existia.
        if ((adapter?.Id ?? AnyWifi()) is { } id)
        {
            progress?.Report(RepairStep.Restart);
            await changes.RestartAdapterAsync(id, cancellation).ConfigureAwait(false);
        }

        progress?.Report(RepairStep.Check);
        var online = await probe.WaitOnlineAsync(Optimizer.OfflineLimit, cancellation).ConfigureAwait(false);
        return Finish(online);

        RepairResult Finish(bool online)
        {
            var elapsed = time.GetElapsedTime(started);
            store.Update(h => h.Save(new AdjustmentRecord(
                Guid.NewGuid(), AdjustmentKind.Repair, time.GetLocalNow(), null, null,
                !online ? "A internet não voltou" : wasOnline ? $"Conexão refeita em {ConnectionText.HowLong(elapsed)}" : $"A conexão voltou em {ConnectionText.HowLong(elapsed)}")));
            return new RepairResult(online, wasOnline, elapsed);
        }
    }

    /// <summary>A internet responde e os sites abrem (o DNS também responde).</summary>
    private async Task<bool> WorksAsync(AdapterInfo? adapter, CancellationToken cancellation) =>
        adapter is not null
        && await probe.IsOnlineAsync(cancellation).ConfigureAwait(false)
        && await probe.MeasureDnsAsync(cancellation).ConfigureAwait(false) is not null;

    /// <summary>Se o DNS que o Clarion colocou parou de responder, volta para o de antes.</summary>
    private async Task<bool> RestoreDnsAsync(CancellationToken cancellation)
    {
        if (store.Current.Adjustments.FirstOrDefault(a => a is { Kind: AdjustmentKind.FastDns, CanUndo: true }) is not { } dns
            || !await changes.UndoAsync(dns, cancellation).ConfigureAwait(false))
        {
            return false;
        }

        store.Update(h => h.Save(dns with { Undone = true }));
        return true;
    }

    private static string? AnyWifi()
    {
        try
        {
            return System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => n.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211)?.Id;
        }
        catch (System.Net.NetworkInformation.NetworkInformationException)
        {
            return null;
        }
    }
}
