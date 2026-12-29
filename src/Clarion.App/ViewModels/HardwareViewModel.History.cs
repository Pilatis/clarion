using CommunityToolkit.Mvvm.ComponentModel;
using Clarion.App.Controls;
using Clarion.Core.Hardware;

namespace Clarion.App.ViewModels;

/// <summary>A aba Histórico: temperatura por hora ou dia, o que mudou e quanto o disco foi usado.</summary>
public sealed partial class HardwareViewModel
{
    private const int MostChanges = 6;
    private const int UseDays = 30;
    private const string ProcessorName = "Processador";

    private IReadOnlyList<(DateTimeOffset Start, HeatPeriod? Heat)> _periods = [];

    [ObservableProperty]
    public partial HistoryRange Range { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChoosePart))]
    public partial IReadOnlyList<HistoryPart> HistoryParts { get; set; } = [];

    public bool CanChoosePart => HistoryParts.Count > 1;

    [ObservableProperty]
    public partial HistoryPart? SelectedHistory { get; set; }

    [ObservableProperty]
    public partial string HistoryTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HistorySubtitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<HourBar>? Bars { get; set; }

    [ObservableProperty]
    public partial double BarsMaximum { get; set; } = 70;

    [ObservableProperty]
    public partial string BarsMaximumText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int SelectedBar { get; set; } = -1;

    [ObservableProperty]
    public partial IReadOnlyList<HardwareRow> Changes { get; set; } = [];

    [ObservableProperty]
    public partial string UseTitle { get; set; } = "Uso do SSD";

    [ObservableProperty]
    public partial string UseNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<HardwareFact> UseFacts { get; set; } = [];

    partial void OnTabChanged(HardwareTab value)
    {
        if (value == HardwareTab.History)
        {
            RenderHistory();
        }
    }

    partial void OnRangeChanged(HistoryRange value) => Restart();

    partial void OnSelectedHistoryChanged(HistoryPart? oldValue, HistoryPart? newValue)
    {
        if (newValue is not null && oldValue?.Key != newValue.Key)
        {
            Restart();
        }
    }

    partial void OnSelectedBarChanged(int value) => RenderChartText();

    /// <summary>Outro gráfico: as barras sobem de novo e nada fica escolhido.</summary>
    private void Restart()
    {
        SelectedBar = -1;
        Bars = null;
        RenderHistory();
    }

    private void RenderHistory()
    {
        var history = _monitor.History;
        var parts = _snapshot.Disks.Select(d => new HistoryPart(d.Disk.Key, HardwareText.Name(d.Disk)))
            .Append(new HistoryPart(HardwareHistory.ProcessorKey, ProcessorName))
            .Concat(_snapshot.Gpus.Where(g => g.TemperatureC is not null).Select(g => new HistoryPart(HardwareHistory.GpuKey(g.Name), "Placa de vídeo")))
            .Where(p => history.Find(p.Key) is { Days.Count: > 0 }).DistinctBy(p => p.Key).ToList();
        if (!parts.SequenceEqual(HistoryParts))
        {
            HistoryParts = parts;
        }

        if (SelectedHistory is null || !parts.Contains(SelectedHistory))
        {
            SelectedHistory = parts.FirstOrDefault();
        }

        RenderChart(history);
        RenderChanges(history);
        RenderUse(history);
    }

    private void RenderChart(HardwareHistory history)
    {
        var now = _time.GetLocalNow();
        var part = SelectedHistory is { } chosen ? history.Find(chosen.Key) : null;
        _periods = Range switch
        {
            HistoryRange.Day => HardwareHistory.LastDay(part, now),
            HistoryRange.Week => HardwareHistory.LastDays(part, now, 7),
            _ => HardwareHistory.LastDays(part, now, 30),
        };
        var highest = _periods.Max(p => p.Heat?.Maximum) ?? 0;
        BarsMaximum = Math.Max(70, Math.Ceiling((highest + 5) / 10.0) * 10);
        BarsMaximumText = HardwareText.Degrees((int)BarsMaximum);
        Bars = [.. _periods.Select(p => Bar(p.Start, p.Heat, now))];
        RenderChartText();
    }

    private HourBar Bar(DateTimeOffset start, HeatPeriod? heat, DateTimeOffset now)
    {
        var label = Range == HistoryRange.Day ? $"{start.Hour}h" : start.ToString("dd/MM", s_culture);
        var title = PeriodTitle(start, now);
        return heat is null
            ? new HourBar(label, 0, HourTone.Off, $"{title}\nSem medição: PC desligado ou Clarion fechado")
            : new HourBar(label, heat.Maximum, heat.HotSamples > 0 ? HourTone.Unstable : HourTone.Normal,
                $"{title}\nMais alta: {HardwareText.Degrees(heat.Maximum)}\nMédia: {HardwareText.Degrees((int)Math.Round(heat.Average))}\nMais baixa: {HardwareText.Degrees(heat.Minimum)}");
    }

    private string PeriodTitle(DateTimeOffset start, DateTimeOffset now)
    {
        var day = (now.Date - start.Date).Days switch { 0 => "Hoje", 1 => "Ontem", _ => start.ToString("dd/MM", s_culture) };
        return Range == HistoryRange.Day ? $"{day}, das {start.Hour}h às {start.AddHours(1).Hour}h" : day;
    }

    private void RenderChartText()
    {
        if (SelectedHistory is not { } part)
        {
            (HistoryTitle, HistorySubtitle) = ("Ainda não há histórico", "Nenhuma peça informou a temperatura até agora. O gráfico começa com a primeira medição.");
            return;
        }

        var now = _time.GetLocalNow();
        if (SelectedBar >= 0 && SelectedBar < _periods.Count)
        {
            var (start, heat) = _periods[SelectedBar];
            HistoryTitle = $"{PeriodTitle(start, now)}: {(heat is null ? "sem medição" : $"até {HardwareText.Degrees(heat.Maximum)}")}";
            HistorySubtitle = heat is null
                ? "O PC estava desligado ou o Clarion estava fechado."
                : $"Média de {HardwareText.Degrees((int)Math.Round(heat.Average))}, a mais baixa foi {HardwareText.Degrees(heat.Minimum)}. {heat.Samples} {(heat.Samples == 1 ? "medição" : "medições")}.";
            return;
        }

        var hot = _periods.Count(p => p.Heat is { HotSamples: > 0 });
        var unit = Range == HistoryRange.Day ? (hot == 1 ? "hora" : "horas") : hot == 1 ? "dia" : "dias";
        HistoryTitle = hot > 0 ? $"{part.Name} passou do normal em {hot} {unit}"
            : _periods.All(p => p.Heat is null) ? $"{part.Name}: sem medição neste período"
            : $"{part.Name} ficou na temperatura normal";
        HistorySubtitle = $"Temperatura mais alta de cada {(Range == HistoryRange.Day ? "hora" : "dia")}. Clique numa barra para ver os detalhes.";
    }

    private void RenderChanges(HardwareHistory history)
    {
        var now = _time.GetLocalNow();
        var names = _snapshot.Disks.GroupBy(d => d.Disk.Name).ToDictionary(g => g.Key, g => HardwareText.Name(g.First().Disk));
        var parts = history.Changes.Select(c =>
        {
            var name = names.GetValueOrDefault(c.Part, c.Part);
            var (title, badge, tone) = c.Kind switch
            {
                ChangeKind.Life => ($"{name}: vida de {c.From}% para {c.To}%", "Desgaste", ProtectionTone.Neutral),
                ChangeKind.Errors => ($"{name}: erros de {c.From:N0} para {c.To:N0}", "Piorou", ProtectionTone.Danger),
                _ => ($"{name} chegou a {HardwareText.Degrees((int)c.To)}", "Quente", ProtectionTone.Warning),
            };
            return (c.When, Icon: names.ContainsKey(c.Part) ? LineIconKind.Disk : c.Part == ProcessorName ? LineIconKind.Chip : LineIconKind.Gpu, Title: title, Badge: badge, Tone: tone);
        });
        var windows = (_snapshot.Signals.Signals ?? []).Where(s => s.Kind is SignalKind.UnexpectedShutdown or SignalKind.BlueScreen).Select(s =>
            (s.When, Icon: s.Kind == SignalKind.BlueScreen ? LineIconKind.BlueScreen : LineIconKind.Power,
                Title: s.Kind == SignalKind.BlueScreen ? "O Windows parou com tela azul" : "O PC desligou sem aviso", Badge: "Windows", Tone: ProtectionTone.Warning));
        List<HardwareRow> rows = [.. parts.Concat(windows).OrderByDescending(c => c.When).Take(MostChanges)
            .Select((c, i) => new HardwareRow(c.Icon, c.Title, Capital(HardwareText.When(c.When, now)), c.Badge, c.Tone, i))];
        if (!rows.SequenceEqual(Changes))
        {
            Changes = rows;
        }
    }

    private void RenderUse(HardwareHistory history)
    {
        var chosen = _snapshot.Disks.FirstOrDefault(d => d.Disk.Key == SelectedHistory?.Key) ?? _snapshot.Disks.FirstOrDefault(d => d.Disk.Kind == DiskKind.Ssd) ?? (_snapshot.Disks.Count > 0 ? _snapshot.Disks[0] : null);
        if (chosen is null)
        {
            (UseTitle, UseNote, UseFacts) = ("Uso do disco", "Nenhum disco respondeu até agora.", []);
            return;
        }

        var use = HardwareHistory.Use(history.Find(chosen.Disk.Key), DateOnly.FromDateTime(_time.GetLocalNow().Date), UseDays);
        UseTitle = $"Uso do {HardwareText.Name(chosen.Disk)}";
        UseNote = use is null ? "Os números aparecem depois do primeiro dia inteiro de medição."
            : use.Days < UseDays - 1 ? $"O histórico cobre {(use.Days == 1 ? "1 dia" : $"{use.Days} dias")} até agora." : string.Empty;
        var period = $"em {use?.Days ?? UseDays} {(use?.Days == 1 ? "dia" : "dias")}";
        var facts = new List<HardwareFact>
        {
            new($"gravados {period}", use?.WrittenBytes is { } written ? HardwareText.Written(written) : None),
            new("por dia, em média", use?.WrittenPerDay is { } daily ? HardwareText.Written(daily) : None),
        };
        facts.Add(chosen.Disk.Kind == DiskKind.Hdd
            ? new("ligado no total", chosen.Reading?.PowerOnHours is { } hours ? $"{hours.ToString("N0", s_culture)} h" : None)
            : new($"de vida {period}", use is { LifeBefore: { } before, LifeNow: { } after } ? before == after ? $"{after}%" : $"{before}% → {after}%" : None));
        facts.Add(new("erros novos", use?.NewErrors is { } errors ? HardwareText.Count(errors) : None, use?.NewErrors > 0 ? ProtectionTone.Danger : ProtectionTone.Neutral));
        if (!facts.SequenceEqual(UseFacts))
        {
            UseFacts = facts;
        }
    }

    private static string Capital(string text) => char.ToUpper(text[0], s_culture) + text[1..];
}
