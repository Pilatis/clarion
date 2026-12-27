namespace Clarion.Core.Network;

/// <summary>Uma mudança que o Clarion sabe fazer na conexão e desfazer depois.</summary>
public interface INetworkAdjustment
{
    AdjustmentKind Kind { get; }

    /// <summary>Adaptador em que age, para desfazer no lugar certo.</summary>
    string? AdapterId { get; }

    /// <summary>O que vai ser colocado, quando há mais de uma opção.</summary>
    string? Target { get; }

    /// <summary>Como está agora, em texto, para poder voltar. Nulo = não deu para ler, então não mexe.</summary>
    Task<string?> ReadAsync(CancellationToken cancellation);

    Task<bool> ApplyAsync(CancellationToken cancellation);

    /// <summary>O que esta mudança tenta melhorar.</summary>
    AdjustmentGoal Goal { get; }
}

/// <summary>O que comparar antes e depois.</summary>
public enum AdjustmentGoal
{
    Ping,
    Dns,
}

/// <summary>Desfaz um ajuste a partir do registro guardado.</summary>
public interface IAdjustmentUndo
{
    Task<bool> UndoAsync(AdjustmentRecord record, CancellationToken cancellation);
}

/// <summary>Mede a conexão para o antes e depois.</summary>
public interface IConnectionMeter
{
    /// <summary>Mede o ping por alguns segundos.</summary>
    Task<PingStats> MeasureAsync(CancellationToken cancellation);

    /// <summary>Tempo do DNS em uso; nulo se os sites não estão abrindo.</summary>
    Task<double?> MeasureDnsAsync(CancellationToken cancellation);

    /// <summary>Espera a internet voltar. Falso se passou do tempo.</summary>
    Task<bool> WaitOnlineAsync(TimeSpan limit, CancellationToken cancellation);
}

/// <summary>Em que pé está cada etapa.</summary>
public enum OptimizeStage
{
    Applying,
    Measuring,
    Kept,
    UndoneNoGain,
    UndoneOffline,
    Failed,
}

/// <summary>Aviso de andamento.</summary>
public sealed record OptimizeProgress(AdjustmentKind Kind, OptimizeStage Stage);

/// <summary>Como terminou.</summary>
/// <param name="Before">Medição inicial.</param>
/// <param name="After">Medição com o que ficou ligado.</param>
/// <param name="DnsBefore">DNS antes, se ele entrou.</param>
/// <param name="DnsAfter">DNS depois.</param>
/// <param name="Kept">O que ajudou e ficou.</param>
/// <param name="Undone">O que foi desfeito.</param>
/// <param name="Cancelled">A pessoa parou no meio e tudo voltou.</param>
/// <param name="UndoFailed">Algo não quis voltar; continua no Histórico para tentar de novo.</param>
public sealed record OptimizeResult(
    PingStats Before,
    PingStats After,
    double? DnsBefore,
    double? DnsAfter,
    IReadOnlyList<AdjustmentRecord> Kept,
    IReadOnlyList<AdjustmentKind> Undone,
    bool Cancelled = false,
    bool UndoFailed = false);

/// <summary>
/// Otimiza um ajuste por vez: guarda como estava, muda, espera a internet, mede de novo e só
/// mantém o que melhorou. O registro vai para o disco antes da mudança, então nem uma queda de
/// energia no meio deixa o PC sem caminho de volta.
/// </summary>
public sealed class Optimizer(IConnectionMeter meter, IAdjustmentUndo undo, Action<AdjustmentRecord> save, Action<Guid> forget, TimeProvider time)
{
    public static readonly TimeSpan OfflineLimit = TimeSpan.FromSeconds(30);

    public async Task<OptimizeResult> RunAsync(
        IReadOnlyList<INetworkAdjustment> adjustments, IProgress<OptimizeProgress>? progress, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(adjustments);
        var kept = new List<AdjustmentRecord>();
        var undone = new List<AdjustmentKind>();
        AdjustmentRecord? current = null;
        var undoFailed = false;
        var before = PingStats.Empty;
        var after = before;
        double? dnsBefore = null, dnsAfter = null;

        try
        {
            before = after = await meter.MeasureAsync(cancellation).ConfigureAwait(false);
            if (adjustments.Any(a => a.Goal == AdjustmentGoal.Dns))
            {
                dnsBefore = dnsAfter = await meter.MeasureDnsAsync(cancellation).ConfigureAwait(false);
            }

            foreach (var adjustment in adjustments)
            {
                cancellation.ThrowIfCancellationRequested();
                progress?.Report(new OptimizeProgress(adjustment.Kind, OptimizeStage.Applying));
                if (await adjustment.ReadAsync(cancellation).ConfigureAwait(false) is not { } previous)
                {
                    progress?.Report(new OptimizeProgress(adjustment.Kind, OptimizeStage.Failed));
                    continue;
                }

                current = new AdjustmentRecord(
                    Guid.NewGuid(), adjustment.Kind, time.GetLocalNow(), adjustment.AdapterId, previous, string.Empty, Pending: true, Applied: adjustment.Target);
                save(current);

                // Daqui até medir, a mudança pode já ter pegado mesmo se o comando reclamar.
                if (!await adjustment.ApplyAsync(cancellation).ConfigureAwait(false))
                {
                    undoFailed |= !await RevertAsync(current).ConfigureAwait(false);
                    current = null;
                    progress?.Report(new OptimizeProgress(adjustment.Kind, OptimizeStage.Failed));
                    continue;
                }

                progress?.Report(new OptimizeProgress(adjustment.Kind, OptimizeStage.Measuring));
                var online = await meter.WaitOnlineAsync(OfflineLimit, cancellation).ConfigureAwait(false);
                var better = false;
                var detail = string.Empty;
                if (online && adjustment.Goal == AdjustmentGoal.Dns)
                {
                    var now = await meter.MeasureDnsAsync(cancellation).ConfigureAwait(false);
                    online = now is not null;
                    better = now is { } n && (dnsAfter is not { } old || n < old * 0.9);
                    if (better)
                    {
                        detail = ConnectionText.Change("Resposta", dnsAfter, now!.Value);
                        dnsAfter = now;
                    }
                }
                else if (online)
                {
                    var now = await meter.MeasureAsync(cancellation).ConfigureAwait(false);
                    online = now.HasReplies || !after.HasReplies;
                    better = Improved(after, now);
                    if (better)
                    {
                        detail = ConnectionText.Change(after, now);
                        after = now;
                    }
                }

                if (better)
                {
                    current = current with { Pending = false, Detail = detail };
                    save(current);
                    kept.Add(current);
                    current = null;
                    progress?.Report(new OptimizeProgress(adjustment.Kind, OptimizeStage.Kept));
                    continue;
                }

                undoFailed |= !await RevertAsync(current).ConfigureAwait(false);
                current = null;
                undone.Add(adjustment.Kind);
                progress?.Report(new OptimizeProgress(adjustment.Kind, online ? OptimizeStage.UndoneNoGain : OptimizeStage.UndoneOffline));
                await meter.WaitOnlineAsync(OfflineLimit, cancellation).ConfigureAwait(false);
            }

            return new OptimizeResult(before, after, dnsBefore, dnsAfter, kept, undone, UndoFailed: undoFailed);
        }
        catch (OperationCanceledException)
        {
            foreach (var record in kept.AsEnumerable().Reverse().Prepend(current).OfType<AdjustmentRecord>())
            {
                undoFailed |= !await RevertAsync(record).ConfigureAwait(false);
            }

            return new OptimizeResult(before, before, dnsBefore, dnsBefore, [], undone, Cancelled: true, UndoFailed: undoFailed);
        }
    }

    /// <summary>Melhorou de um jeito que não é só variação da medida.</summary>
    public static bool Improved(PingStats before, PingStats after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return after.HasReplies && (!before.HasReplies || (after.Score <= before.Score * 0.85 && before.Score - after.Score >= 4));
    }

    private async Task<bool> RevertAsync(AdjustmentRecord record)
    {
        // Voltar ao que era nunca é interrompido pelo cancelamento.
        if (await undo.UndoAsync(record, CancellationToken.None).ConfigureAwait(false))
        {
            forget(record.Id);
            return true;
        }

        // Continua na lista, com botão de desfazer.
        save(record with { Pending = false, Detail = "Não deu para desfazer sozinho" });
        return false;
    }
}
