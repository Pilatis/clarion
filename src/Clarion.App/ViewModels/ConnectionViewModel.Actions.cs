using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Controls;
using Clarion.App.Services;
using Clarion.App.Services.Connection;
using Clarion.Core.Network;

namespace Clarion.App.ViewModels;

/// <summary>Otimizar, comparar DNS, reparar e desfazer.</summary>
public sealed partial class ConnectionViewModel
{
    /// <summary>O que o último teste mostrou que vale tentar.</summary>
    private List<OptimizeChoice> Planned { get; } = [];

    private OptimizeResult? _result;

    [ObservableProperty]
    public partial IReadOnlyList<OptimizeChoice> Choices { get; set; } = [];

    // ---------- Otimizar ----------

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void AskOptimize()
    {
        List<OptimizeChoice> choices = [.. Planned];
        if (_adapter is { IsWifi: true } && !_settings.Current.StablePingInGames)
        {
            choices.Add(new OptimizeChoice(null, LineIconKind.Game, "Ping estável", "Pausa a busca por outras redes enquanto você joga"));
        }

        if (choices.Count > 0)
        {
            Choices = choices;
            Dialog = ConnectionDialog.Optimize;
        }
    }

    [RelayCommand]
    private Task OptimizeAsync()
    {
        CloseDialog();
        var chosen = Choices.Where(c => c.IsSelected).ToList();
        if (chosen.Any(c => c.Kind is null))
        {
            SetStablePing(true);
        }

        var best = DnsChoice.Better(_dns)?.Provider;
        return RunAdjustmentsAsync([.. chosen.Where(c => c.Kind is not null)], best);
    }

    private async Task RunAdjustmentsAsync(IReadOnlyList<OptimizeChoice> chosen, DnsProvider? dns)
    {
        if (chosen.Count == 0 || _adapter is not { } adapter)
        {
            return;
        }

        List<INetworkAdjustment> adjustments = [];
        foreach (var choice in chosen)
        {
            switch (choice.Kind)
            {
                case AdjustmentKind.PreferFiveGhz when _options?.Band is { } band:
                    adjustments.Add(_changes.PreferFiveGhz(adapter, band));
                    break;
                case AdjustmentKind.WifiPower:
                    adjustments.Add(_changes.MaximumWifiPower());
                    break;
                case AdjustmentKind.FastDns when dns is not null:
                    adjustments.Add(_changes.UseDns(adapter, dns));
                    break;
            }
        }

        var steps = new List<ConnectionStep> { new(LineIconKind.Undo, "Guardar e medir como está hoje", "Para comparar e poder desfazer com um clique", 0) };
        steps.AddRange(chosen.Select((c, i) => new ConnectionStep(c.Icon, c.Title, c.Detail, i + 1)));
        steps.Add(new ConnectionStep(LineIconKind.Pulse, "Conferir o caminho de novo", "Do PC até a internet, com o que ficou", steps.Count));
        SetSteps([.. steps]);
        (RouterState, OperatorState, InternetState) = (SegmentState.Measuring, SegmentState.Measuring, SegmentState.Measuring);
        (RouterText, OperatorText, InternetText) = (string.Empty, string.Empty, string.Empty);

        var token = BeginWork(ConnectionWork.Optimizing, TimeSpan.FromSeconds(16 + chosen.Sum(c => c.Kind == AdjustmentKind.FastDns ? 6 : c.Kind == AdjustmentKind.WifiPower ? 10 : 22)));
        Steps[0].Begin();
        try
        {
            using var hold = _monitor.Hold();
            var optimizer = new Optimizer(_probe, _changes, r => _store.Update(h => h.Save(r)), id => _store.Update(h => h.Forget(id)), _time);
            var progress = new Progress<OptimizeProgress>(p => OnProgress(p, chosen));
            var result = await Task.Run(() => optimizer.RunAsync(adjustments, progress, token), CancellationToken.None);
            if (result.Cancelled)
            {
                Show(result.UndoFailed
                    ? "Parei, mas um ajuste não quis voltar sozinho. Ele está no Histórico, com o botão Desfazer."
                    : "Parei e deixei tudo como era.", result.UndoFailed);
                return;
            }

            // Daqui em diante os ajustes já estão decididos: parar só pula a conferência.
            Steps[^1].Begin();
            await RefreshReadingAsync(token);
            Steps[^1].Finish();
            ShowResult(result);
        }
        catch (OperationCanceledException)
        {
            // Só a conferência final foi interrompida.
            Show("Os ajustes que ajudaram ficaram. Você pode desfazer cada um no Histórico.");
        }
        finally
        {
            EndWork();
            RenderHistory();
        }
    }

    private void OnProgress(OptimizeProgress progress, IReadOnlyList<OptimizeChoice> chosen)
    {
        var index = chosen.ToList().FindIndex(c => c.Kind == progress.Kind) + 1;
        if (Work != ConnectionWork.Optimizing || index <= 0 || index >= Steps.Count)
        {
            return;
        }

        if (Steps[0].Tone == ProtectionTone.Busy)
        {
            Steps[0].Finish("Guardado. Dá para desfazer com um clique");
        }

        var step = Steps[index];
        switch (progress.Stage)
        {
            case OptimizeStage.Applying:
                step.Begin(progress.Kind == AdjustmentKind.PreferFiveGhz ? "O Wi-Fi reinicia e volta em alguns segundos" : "Mudando agora");
                break;
            case OptimizeStage.Measuring:
                step.Begin("Vendo se melhorou de verdade");
                break;
            case OptimizeStage.Kept:
                step.Finish(_store.Current.Adjustments.FirstOrDefault(a => a.Kind == progress.Kind && a.CanUndo)?.Detail is { Length: > 0 } detail ? detail : "Ajudou e ficou ligado");
                break;
            case OptimizeStage.UndoneNoGain:
                step.Set("Desfeito", ProtectionTone.Neutral, "Não fez diferença, então voltei como era");
                break;
            case OptimizeStage.UndoneOffline:
                step.Set("Desfeito", ProtectionTone.Warning, "A internet não voltou bem, então voltei como era");
                break;
            default:
                step.Set("Não deu", ProtectionTone.Warning, "O Windows não deixou mudar. Ficou como era");
                break;
        }
    }

    /// <summary>Mede o caminho de novo depois de uma mudança, sem o teste inteiro.</summary>
    private async Task RefreshReadingAsync(CancellationToken token)
    {
        var adapter = await Task.Run(_probe.FindAdapter, token);
        var reading = await _probe.PingPathAsync(adapter, TimeSpan.FromSeconds(6), token);
        var dns = await _probe.TimeDnsAsync(adapter, token);
        var options = await _changes.ReadOptionsAsync(adapter, token);
        var signal = adapter is null ? null : await Task.Run(() => _probe.ReadSignal(adapter), token);
        (_adapter, _reading, _dns, _options, _signal, _testedAt) = (adapter, reading, dns, options, signal, _time.GetLocalNow());
        _down = null;
    }

    // ---------- Antes e depois ----------

    [ObservableProperty]
    public partial string ResultTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ResultText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ResultNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ResultIsGood { get; set; }

    [ObservableProperty]
    public partial MascotMood ResultMood { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<CompareRow> Comparison { get; set; } = [];

    private void ShowResult(OptimizeResult result)
    {
        _result = result;
        ResultIsGood = result.Kept.Count > 0;
        ResultMood = ResultIsGood ? MascotMood.Celebrating : MascotMood.Happy;
        ResultTitle = ResultIsGood ? "Melhorou de verdade" : "Já estava no melhor que dá";
        ResultText = result.Kept.Count switch
        {
            0 => "Testei, medi de novo e nada ajudou. Deixei tudo como era.",
            1 => "Um ajuste ajudou. Medi antes e depois para comparar.",
            var n => $"{n} ajustes ajudaram. Medi antes e depois para comparar.",
        };

        List<CompareRow> rows = [];
        if (result.Kept.Any(k => k.Kind != AdjustmentKind.FastDns))
        {
            rows.Add(Compare("Ping", result.Before.AverageMs, result.After.AverageMs, ConnectionText.Ms));
            rows.Add(Compare("Oscilação", result.Before.JitterMs, result.After.JitterMs, ConnectionText.Ms));
            rows.Add(Compare("Perda", result.Before.LossPercent, result.After.LossPercent, ConnectionText.Percent));
        }

        if (result.Kept.Any(k => k.Kind == AdjustmentKind.FastDns) && result.DnsAfter is { } after)
        {
            rows.Add(result.DnsBefore is { } before
                ? Compare("Abrir sites", before, after, ConnectionText.Ms)
                : new CompareRow("Abrir sites", "sem resposta", ConnectionText.Ms(after), 1, 0.2, true));
        }

        Comparison = rows;
        ResultNote = result.UndoFailed ? "Um ajuste não quis voltar sozinho. Ele está no Histórico, com o botão Desfazer."
            : ResultIsGood ? $"{Join(result.Kept.Select(k => Name(k)))} {(result.Kept.Count == 1 ? "ficou ligado" : "ficaram ligados")}. Dá para desfazer cada um no Histórico."
            : "Se a internet ainda trava, o motivo está no sinal, no roteador ou na operadora.";
        Dialog = ConnectionDialog.Result;
        Finished?.Invoke(this, ResultIsGood ? "Sua conexão melhorou. Veja o antes e depois." : "Terminei. Sua conexão já estava no melhor que dá.");
    }

    [RelayCommand]
    private async Task UndoResultAsync()
    {
        CloseDialog();
        if (_result is not { Kept.Count: > 0 } result)
        {
            return;
        }

        var ids = result.Kept.Select(k => k.Id).ToHashSet();
        await UndoRecordsAsync([.. _store.Current.Adjustments.Where(a => ids.Contains(a.Id) && a.CanUndo)]);
    }

    private static CompareRow Compare(string name, double before, double after, Func<double, string> format)
    {
        var top = Math.Max(Math.Max(before, after), 0.001);
        return new CompareRow(name, format(before), format(after), Math.Max(0.01, before / top), Math.Max(0.01, after / top), after < before);
    }

    // ---------- DNS ----------

    [ObservableProperty]
    public partial IReadOnlyList<DnsRow> DnsRows { get; set; } = [];

    [ObservableProperty]
    public partial string DnsActionText { get; set; } = string.Empty;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void CompareDns()
    {
        var measured = _dns.Where(d => d.Milliseconds is not null).ToList();
        if (measured.Count == 0)
        {
            return;
        }

        var slowest = measured.Max(d => d.Milliseconds!.Value);
        var fastest = measured.MinBy(d => d.Milliseconds);
        var inUse = DnsProvider.ByAddress(_adapter?.Dns.Select(a => a.ToString()).FirstOrDefault());
        DnsRows = [.. _dns
            .Where(d => d.Provider is null || d.Provider != inUse)
            .OrderBy(d => d.Milliseconds ?? double.MaxValue)
            .Select(d =>
            {
                var best = ReferenceEquals(d, fastest) || (d.Provider is null && fastest?.Provider == inUse && inUse is not null);
                var (name, detail) = d.Provider is { } p
                    ? (p.Name, p.IPv4[0] + (p.Note is null ? string.Empty : ", " + p.Note))
                    : inUse is not null ? (inUse.Name, inUse.IPv4[0])
                    : ("O seu", _options is { ManualDns: true } ? "Escolhido à mão" : "Automático, pelo roteador");
                return new DnsRow(
                    name, detail, d.Milliseconds is { } ms ? ConnectionText.Ms(ms) : "Sem resposta", d.Milliseconds is { } v ? Math.Max(0.04, v / slowest) : 0,
                    d.Provider is null ? "Em uso" : best ? "Mais rápido" : string.Empty, d.Provider is null ? ProtectionTone.Neutral : ProtectionTone.Good, best);
            })];
        _dnsToUse = _options is { ManagedNetwork: true } ? null : DnsChoice.Better(_dns)?.Provider;
        DnsActionText = _dnsToUse is null ? string.Empty : $"Usar {_dnsToUse.Name}";
        Dialog = ConnectionDialog.Dns;
    }

    private DnsProvider? _dnsToUse;

    [RelayCommand]
    private Task UseDnsAsync()
    {
        CloseDialog();
        return _dnsToUse is { } provider
            ? RunAdjustmentsAsync([new OptimizeChoice(AdjustmentKind.FastDns, LineIconKind.Globe, $"Usar o DNS {Of(provider)}", "Troca e testa se os sites continuam abrindo")], provider)
            : Task.CompletedTask;
    }

    // ---------- Reparar ----------

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void AskRepair() => Dialog = ConnectionDialog.Repair;

    [RelayCommand]
    private async Task RepairAsync()
    {
        CloseDialog();
        SetSteps(
            new ConnectionStep(LineIconKind.Globe, "Limpar endereços guardados", "Endereços antigos de sites que podem estar errados", 0),
            new ConnectionStep(LineIconKind.Refresh, "Pedir um endereço novo ao roteador", "Resolve quando o PC e o roteador se desentendem", 1),
            new ConnectionStep(LineIconKind.Wifi, "Reiniciar o adaptador de rede", "Como desligar e ligar o Wi-Fi", 2),
            new ConnectionStep(LineIconKind.Pulse, "Conferir a internet", "Vendo se os sites voltaram a abrir", 3));
        (RouterState, OperatorState, InternetState) = (SegmentState.Measuring, SegmentState.NotMeasured, SegmentState.NotMeasured);
        (RouterText, OperatorText, InternetText) = (string.Empty, string.Empty, string.Empty);
        var token = BeginWork(ConnectionWork.Repairing, TimeSpan.FromSeconds(30));
        RepairResult? result = null;
        try
        {
            var repair = new ConnectionRepair(_probe, _changes, _monitor, _store, _time);
            var progress = new Progress<RepairStep>(step =>
            {
                for (var i = 0; i < Steps.Count; i++)
                {
                    if (i < (int)step)
                    {
                        Steps[i].Finish();
                    }
                    else if (i == (int)step)
                    {
                        Steps[i].Begin();
                    }
                }
            });
            result = await Task.Run(() => repair.RunAsync(progress, token), CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            Show("Parei o reparo.");
        }
        finally
        {
            EndWork();
            RenderHistory();
        }

        if (result is { Online: true })
        {
            var time = ConnectionText.HowLong(result.Elapsed);
            Show(result.WasOnline ? $"Conexão refeita em {time}." : $"A internet voltou em {time}.");
            Finished?.Invoke(this, "O reparo terminou e a internet está funcionando.");
        }
        else if (result is not null)
        {
            Finished?.Invoke(this, "O reparo terminou, mas a internet não voltou.");
            await OfferResetAsync();
        }
    }

    private async Task OfferResetAsync()
    {
        var yes = _dialogs.Confirm(new ConfirmRequest(
            "Refazer a rede do Windows?",
            "O reparo rápido não resolveu. Posso devolver a rede do Windows ao padrão de fábrica.",
            ["Só vale depois de reiniciar o PC, e quem reinicia é você, quando quiser."],
            ["Se você configurou IP fixo, VPN ou DNS à mão, vai precisar configurar de novo.", "Antes disso, vale tirar o roteador da tomada por 30 segundos."],
            "Refazer a rede",
            "Agora não"));
        if (yes)
        {
            var ok = await _changes.ResetNetworkAsync(CancellationToken.None);
            Show(ok ? "Pronto. Reinicie o PC para a rede nova valer." : "O Windows não deixou refazer a rede.", error: !ok);
        }
        else
        {
            await TestCommand.ExecuteAsync(null);
        }
    }

    // ---------- Desfazer ----------

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task UndoAsync(AdjustmentRow? row) => row is null ? Task.CompletedTask : UndoRecordsAsync([row.Record]);

    private async Task UndoRecordsAsync(IReadOnlyList<AdjustmentRecord> records)
    {
        var failed = 0;
        IsUndoing = true;
        try
        {
            using var hold = _monitor.Hold();
            foreach (var record in records)
            {
                if (await _changes.UndoAsync(record, CancellationToken.None))
                {
                    _store.Update(h => h.Save(record with { Undone = true }));
                }
                else
                {
                    failed++;
                }
            }

            if (records.Any(r => r.Kind == AdjustmentKind.PreferFiveGhz))
            {
                await _probe.WaitOnlineAsync(Optimizer.OfflineLimit, CancellationToken.None);
            }
        }
        finally
        {
            IsUndoing = false;
        }

        Show(failed == 0
            ? records.Count == 1 ? "Desfeito. Voltou a ser como era." : "Tudo desfeito. Voltou a ser como era."
            : "Não consegui desfazer agora. Confira se o Wi-Fi está ligado e tente de novo.", failed > 0);
        RenderHistory();
        RenderHeld();
        if (records.Any(r => r.Kind is AdjustmentKind.PreferFiveGhz or AdjustmentKind.FastDns or AdjustmentKind.WifiPower))
        {
            // O que foi medido com o ajuste ligado não vale mais.
            (_reading, _testedAt) = (null, null);
            RenderIfIdle();
        }
    }

    [ObservableProperty]
    public partial bool IsUndoing { get; set; }

    private static string Name(AdjustmentRecord record) => record.Kind switch
    {
        AdjustmentKind.PreferFiveGhz => "Preferir a rede de 5 GHz",
        AdjustmentKind.FastDns => $"DNS {(DnsProvider.Find(record.Applied) is { } p ? Of(p) : "mais rápido")}",
        AdjustmentKind.WifiPower => "Wi-Fi no desempenho máximo",
        AdjustmentKind.LimitUpdates => "Limite das atualizações do Windows",
        _ => "Reparo rápido",
    };

    private static string Join(IEnumerable<string> names)
    {
        var list = names.ToList();
        return list.Count < 2 ? string.Concat(list) : string.Join(", ", list[..^1]) + " e " + list[^1];
    }
}
