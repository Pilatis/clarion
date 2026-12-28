using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Controls;
using Clarion.Core.Formatting;
using Clarion.Core.Network;

namespace Clarion.App.ViewModels;

/// <summary>A aba Histórico: o que foi medido em cada hora ou dia, as quedas e os ajustes.</summary>
public sealed partial class ConnectionViewModel
{
    [ObservableProperty]
    public partial HistoryRange Range { get; set; }

    [ObservableProperty]
    public partial HistoryMetric Metric { get; set; }

    [ObservableProperty]
    public partial string HistoryTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HistorySubtitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<HourBar>? Bars { get; set; }

    /// <summary>O número do topo do gráfico.</summary>
    [ObservableProperty]
    public partial double BarsMaximum { get; set; } = 100;

    [ObservableProperty]
    public partial string BarsMaximumText { get; set; } = string.Empty;

    /// <summary>A barra escolhida; -1 mostra o período todo.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial int SelectedBar { get; set; } = -1;

    public bool HasSelection => SelectedBar >= 0;

    [ObservableProperty]
    public partial string TilesTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<HistoryTile> HistoryTiles { get; set; } = [];

    private IReadOnlyList<HistorySlot> _slots = [];

    partial void OnTabChanged(ConnectionTab value)
    {
        if (value == ConnectionTab.History)
        {
            RenderHistory();
        }
    }

    partial void OnRangeChanged(HistoryRange value)
    {
        // Barras de outro período: sobem de novo e nada fica escolhido.
        SelectedBar = -1;
        Bars = null;
        RenderHistory();
    }

    partial void OnMetricChanged(HistoryMetric value) => RenderBars();

    partial void OnSelectedBarChanged(int value) => RenderTiles();

    [RelayCommand]
    private void ShowWholeRange() => SelectedBar = -1;

    [ObservableProperty]
    public partial IReadOnlyList<DropRow> Drops { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<AdjustmentRow> Adjustments { get; set; } = [];

    [ObservableProperty]
    public partial bool NotifyDrops { get; set; }

    partial void OnNotifyDropsChanged(bool value)
    {
        if (_settings.Current.NotifyDrops != value)
        {
            _settings.Update(s => s with { NotifyDrops = value });
        }
    }

    private void OnWentDown(object? sender, DropCause cause) => Post(() =>
    {
        _down = cause;
        RenderIfIdle();
    });

    private void OnCameBack(object? sender, ConnectionDrop drop) => Post(() =>
    {
        _down = null;
        if (_reading is { OnlineWithoutPing: false, Internet.HasReplies: false })
        {
            // O último teste foi feito sem internet: não descreve mais nada.
            (_reading, _testedAt) = (null, null);
        }

        RenderHistory();
        RenderIfIdle();
    });

    /// <summary>Durante um teste ou reparo, o caminho na tela é o do trabalho em andamento.</summary>
    private void RenderIfIdle()
    {
        if (!IsWorking)
        {
            Render();
        }
    }

    private void RenderHistory()
    {
        var now = _time.GetLocalNow();
        var history = _store.Current;
        var slots = Range switch
        {
            HistoryRange.Day => history.LastDay(now),
            HistoryRange.Week => history.LastDays(now, 7),
            _ => history.LastDays(now, 30),
        };
        if (HasSelection && _slots.Count > 0 && slots[0].Start != _slots[0].Start)
        {
            // A hora virou: a barra escolhida andou uma casa.
            SelectedBar = Math.Max(-1, SelectedBar - 1);
        }

        _slots = slots;
        HistoryTitle = ConnectionText.Summary(_slots, Range switch
        {
            HistoryRange.Day => "Nas últimas 24 horas",
            HistoryRange.Week => "Nos últimos 7 dias",
            _ => "Nos últimos 30 dias",
        });
        RenderBars();
        RenderTiles();
        Drops = [.. history.Drops.OrderByDescending(d => d.Start).Take(8).Select((d, i) => new DropRow(
            d.Cause switch { DropCause.Wifi => LineIconKind.Wifi, DropCause.Router => LineIconKind.Router, DropCause.Operator => LineIconKind.Tower, _ => LineIconKind.Cross },
            $"{ConnectionText.When(d.Start, now)}, por {ConnectionText.HowLong(d.Duration)}",
            ConnectionText.Explain(d.Cause),
            ConnectionText.Cause(d.Cause),
            d.Cause switch { DropCause.Operator => ProtectionTone.Danger, DropCause.Unknown => ProtectionTone.Neutral, _ => ProtectionTone.Warning },
            i))];
        Adjustments = [.. history.Adjustments.Where(a => !a.Pending).Take(10).Select((a, i) => new AdjustmentRow(
            a,
            a.Kind switch
            {
                AdjustmentKind.PreferFiveGhz => LineIconKind.Wifi,
                AdjustmentKind.FastDns => LineIconKind.Globe,
                AdjustmentKind.WifiPower => LineIconKind.Bolt,
                AdjustmentKind.LimitUpdates => LineIconKind.Download,
                _ => LineIconKind.Wrench,
            },
            Name(a),
            ConnectionText.When(a.When, now) + (a.Detail.Length > 0 ? ". " + a.Detail : string.Empty),
            a.Undone ? "Desfeito" : a.CanUndo ? string.Empty : "Concluído",
            a.CanUndo ? ProtectionTone.Good : ProtectionTone.Neutral,
            i))];
    }

    private void RenderBars()
    {
        HistorySubtitle = (Metric, Range) switch
        {
            (HistoryMetric.Ping, HistoryRange.Day) => "Ping médio de cada hora. Clique numa barra para ver os detalhes.",
            (HistoryMetric.Ping, _) => "Ping médio de cada dia. Clique numa barra para ver os detalhes.",
            (HistoryMetric.Loss, HistoryRange.Day) => "Quanto se perdeu no caminho em cada hora.",
            (HistoryMetric.Loss, _) => "Quanto se perdeu no caminho em cada dia.",
            (_, HistoryRange.Day) => "Quanto o PC baixou e enviou em cada hora.",
            _ => "Quanto o PC baixou e enviou em cada dia.",
        };
        var most = _slots.Select(s => s.Reading).OfType<HourReading>().Select(Height).DefaultIfEmpty(0).Max();

        // Escala mínima: um período calmo aparece baixinho, como deve.
        BarsMaximum = Metric switch
        {
            HistoryMetric.Ping => Math.Max(100, most),
            HistoryMetric.Loss => Math.Max(5, most),
            _ => Math.Max(10 * 1024 * 1024, most),
        };
        BarsMaximumText = Metric switch
        {
            HistoryMetric.Ping => ConnectionText.Ms(BarsMaximum),
            HistoryMetric.Loss => ConnectionText.Percent(BarsMaximum),
            _ => ByteSize.Format((long)BarsMaximum),
        };
        Bars = [.. _slots.Select(Bar)];
    }

    private double Height(HourReading reading) => Metric switch
    {
        HistoryMetric.Ping => reading.AveragePing,
        HistoryMetric.Loss => reading.LossPercent ?? 0,
        _ => reading.DownBytes + reading.UpBytes,
    };

    private HourBar Bar(HistorySlot slot)
    {
        var label = slot.Length > TimeSpan.FromHours(1) ? slot.Start.ToString("dd/MM", s_culture) : $"{slot.Start.Hour}h";
        var title = SlotTitle(slot);
        if (slot.Reading is not { } reading)
        {
            return new HourBar(label, 0, HourTone.Off, $"{title}\nSem medição: PC desligado ou Clarion fechado");
        }

        // Um dia fica amarelo quando alguma hora dele oscilou.
        var tone = reading.WentDown ? HourTone.Down
            : slot.UnstableHours > 0 ? HourTone.Unstable
            : reading.HasEnough ? HourTone.Normal : HourTone.Few;
        var measured = Metric switch
        {
            HistoryMetric.Ping => reading.Samples > 0,
            HistoryMetric.Loss => reading.Asked > 0,
            _ => reading.HasDetails,
        };
        var text = Metric switch
        {
            _ when !measured => "Isto ainda não era medido",
            HistoryMetric.Ping => $"Ping médio de {ConnectionText.Ms(reading.AveragePing)}",
            HistoryMetric.Loss => $"{ConnectionText.Percent(reading.LossPercent ?? 0)} de perda",
            _ => $"{ByteSize.Format(reading.DownBytes)} baixados, {ByteSize.Format(reading.UpBytes)} enviados",
        };
        var state = tone switch
        {
            HourTone.Down when reading.Drops > 0 => $"Caiu {ConnectionText.Times(reading.Drops)}",
            HourTone.Down => "Ficou um tempo sem internet",
            HourTone.Unstable => "Oscilou",
            HourTone.Few => "Poucas medidas para dizer como foi",
            _ => "Normal",
        };
        return new HourBar(label, measured ? Height(reading) : 0, tone, $"{title}\n{text}\n{state}");
    }

    private string SlotTitle(HistorySlot slot)
    {
        var day = (_time.GetLocalNow().Date - slot.Start.Date).Days switch
        {
            0 => "Hoje",
            1 => "Ontem",
            _ => slot.Start.ToString("dd/MM", s_culture),
        };
        return slot.Length > TimeSpan.FromHours(1) ? day : $"{day}, das {slot.Start.Hour}h às {slot.Start.AddHours(1).Hour}h";
    }

    private void RenderTiles()
    {
        var slot = HasSelection && SelectedBar < _slots.Count ? _slots[SelectedBar] : null;
        TilesTitle = slot is not null ? SlotTitle(slot) : Range switch
        {
            HistoryRange.Day => "Últimas 24 horas",
            HistoryRange.Week => "Últimos 7 dias",
            _ => "Últimos 30 dias",
        };
        var reading = slot is not null ? slot.Reading : HourReading.Combine(default, _slots.Select(s => s.Reading));
        HistoryTiles = BuildTiles(reading ?? new HourReading(default, 0, 0, 0, 0));
    }

    private static IReadOnlyList<HistoryTile> BuildTiles(HourReading r)
    {
        const string none = "–";
        var details = r.HasDetails;
        return
        [
            new("Ping médio", r.Samples > 0 ? ConnectionText.Ms(r.AveragePing) : none,
                r is { MinimumPing: { } low, MaximumPing: { } high } ? $"menor {Bare(low)}, maior {ConnectionText.Ms(high)}" : "tempo de resposta"),
            new("Oscilação", r.JitterSamples > 0 ? ConnectionText.Ms(r.JitterMs) : none, "de uma medida para outra"),
            new("Perda", r.LossPercent is { } loss ? ConnectionText.Percent(loss) : none,
                r.Asked > 0 ? $"{Count(r.Lost)} de {Count(r.Asked)} sem resposta" : "perguntas sem resposta", Mark(r is { HasEnough: true, LossPercent: > 1 })),
            new("Sem internet", r.WentDown ? r.Downtime > TimeSpan.Zero ? ConnectionText.HowLong(r.Downtime) : none : r.Samples > 0 ? "0 s" : none,
                r.Drops == 0 ? "nenhuma queda" : r.Drops == 1 ? "1 queda" : $"{Count(r.Drops)} quedas", r.WentDown ? ProtectionTone.Danger : ProtectionTone.Neutral),
            new("Baixado", details ? ByteSize.Format(r.DownBytes) : none, details ? $"pico de {ConnectionText.Speed(r.PeakDown)}" : "pelo PC todo"),
            new("Enviado", details ? ByteSize.Format(r.UpBytes) : none, details ? $"pico de {ConnectionText.Speed(r.PeakUp)}" : "pelo PC todo"),
            new("Sinal do Wi-Fi", r.SignalSamples > 0 ? $"{r.AverageSignal.ToString("0", s_culture)}%" : none,
                r.MinimumSignal is { } weakest ? $"menor {weakest}%" : "só no Wi-Fi"),
            new("Tempo medido", details ? ConnectionText.HowLong(r.Covered) : none, r.Samples == 1 ? "1 resposta" : $"{Count(r.Samples)} respostas"),
        ];
    }

    private static string Bare(double ms) => ms < 1 ? "menos de 1" : ConnectionText.Ms(ms)[..^3];

    private static string Count(int value) => value.ToString("N0", s_culture);
}
