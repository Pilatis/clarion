using Clarion.Core.Network;

namespace Clarion.App.Services.Connection;

/// <summary>Garante que nada fica pela metade na rede.</summary>
public static class NetworkCleanup
{
    /// <summary>Usado pelo desinstalador: desfaz tudo e fecha, sem mostrar janela.</summary>
    public const string UndoAllArgument = "--desfazer-rede";

    /// <summary>Ao abrir: solta apps que ficaram pausados e desfaz um ajuste interrompido no meio.</summary>
    public static async Task RecoverAsync(ConnectionStore store, IAdjustmentUndo undo, IInternetPause pause)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(pause);
        await pause.ResumeAllAsync().ConfigureAwait(false);
        await UndoAsync(store, undo, store.Current.Adjustments.Where(a => a.Pending)).ConfigureAwait(false);
    }

    /// <summary>Deixa a rede como era antes do Clarion.</summary>
    public static async Task UndoAllAsync(ConnectionStore store, IAdjustmentUndo undo, IInternetPause pause)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(pause);
        await pause.ResumeAllAsync().ConfigureAwait(false);
        await UndoAsync(store, undo, store.Current.Adjustments.Where(a => a.CanUndo)).ConfigureAwait(false);
    }

    private static async Task UndoAsync(ConnectionStore store, IAdjustmentUndo undo, IEnumerable<AdjustmentRecord> records)
    {
        ArgumentNullException.ThrowIfNull(undo);
        foreach (var record in records.ToList())
        {
            if (await undo.UndoAsync(record, CancellationToken.None).ConfigureAwait(false))
            {
                store.Update(h => record.Pending ? h.Forget(record.Id) : h.Save(record with { Undone = true }));
            }
            else if (record.Pending)
            {
                store.Update(h => h.Save(record with { Pending = false, Detail = "Não deu para desfazer sozinho" }));
            }
        }
    }
}
