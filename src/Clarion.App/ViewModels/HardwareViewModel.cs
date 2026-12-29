using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Controls;
using Clarion.App.Services;
using Clarion.App.Services.Hardware;
using Clarion.Core.Hardware;

namespace Clarion.App.ViewModels;

/// <summary>
/// Página Saúde do PC. Aqui fica a aba Saúde; a configuração e a ficha técnica estão em
/// HardwareViewModel.Specs.cs, o histórico em .History.cs, o driver da temperatura em .Heat.cs e a cópia de segurança em .Rescue.cs.
/// </summary>
public sealed partial class HardwareViewModel : ObservableObject, IDisposable
{
    private const string None = "–";
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");

    private readonly HardwareMonitor _monitor;
    private readonly SettingsService _settings;
    private readonly ProcessorHeat _heat;
    private readonly DialogService _dialogs;
    private readonly TimeProvider _time;
    private HardwareSnapshot _snapshot = HardwareSnapshot.Empty;
    private bool _active;

    public HardwareViewModel(HardwareMonitor monitor, SettingsService settings, ProcessorHeat heat, DialogService dialogs, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(settings);
        _monitor = monitor;
        _settings = settings;
        _heat = heat;
        _dialogs = dialogs;
        _time = time;
        NotifyProblems = settings.Current.NotifyHardware;
        monitor.Updated += OnUpdated;
        Render(monitor.Current);
    }

    public event EventHandler<string>? NavigateRequested;

    /// <summary>A situação dos discos mudou: o índice do Início depende dela.</summary>
    public event EventHandler? StateChanged;

    [ObservableProperty]
    public partial HardwareTab Tab { get; set; }

    [ObservableProperty]
    public partial string? StatusText { get; set; }

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    [ObservableProperty]
    public partial bool NotifyProblems { get; set; }

    /// <summary>Já há uma leitura das peças.</summary>
    [ObservableProperty]
    public partial bool HasData { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeroMood), nameof(CheckText))]
    [NotifyCanExecuteChangedFor(nameof(CheckCommand))]
    public partial bool IsChecking { get; set; }

    // ---------- Topo ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeroMood))]
    public partial PartState State { get; set; }

    public MascotMood HeroMood => IsChecking || !HasData ? MascotMood.Searching : State >= PartState.Attention ? MascotMood.Worried : MascotMood.Happy;

    public string CheckText => IsChecking ? "Conferindo" : "Conferir de novo";

    [ObservableProperty]
    public partial string Headline { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Explanation { get; set; } = string.Empty;

    public ObservableCollection<LiveSlot<HardwareFact>> Highlights { get; } = [];

    // ---------- Cartões ----------

    public ObservableCollection<LiveSlot<PartCard>> Cards { get; } = [];

    [ObservableProperty]
    public partial string CardsTitle { get; set; } = "Discos";

    [ObservableProperty]
    public partial string CardsNote { get; set; } = string.Empty;

    public ObservableCollection<LiveSlot<HeatRow>> Heat { get; } = [];

    public ObservableCollection<LiveSlot<HardwareRow>> Signals { get; } = [];

    [ObservableProperty]
    public partial string CheckedText { get; set; } = string.Empty;

    // ---------- Faixa do Início ----------

    [ObservableProperty]
    public partial string StripTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StripText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Badge { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ProtectionTone Tone { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<HardwareFact> StripFacts { get; set; } = [];

    /// <summary>A situação dos discos, que entra no índice de saúde.</summary>
    public PartState DiskState => _snapshot.DiskState;

    /// <summary>O pior disco, para o Início dizer qual é.</summary>
    public DiskStatus? WorstDisk => _snapshot.WorstDisk;

    /// <summary>A página apareceu na tela.</summary>
    public void Activate()
    {
        _active = true;
        _monitor.IsWatched = true;
        Render(_monitor.Current);
        RenderHistory();
        _ = LoadSpecsAsync();
    }

    public void Deactivate()
    {
        _active = false;
        _monitor.IsWatched = false;
    }

    public void Dispose()
    {
        _monitor.Updated -= OnUpdated;
        _rescueStop?.Dispose();
    }

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private async Task CheckAsync()
    {
        IsChecking = true;
        try
        {
            // Um instante mínimo para dar para ver que ela conferiu mesmo.
            await Task.WhenAll(_monitor.RefreshAsync(), LoadSpecsAsync(again: true), Task.Delay(1500));
            Render(_monitor.Current);
            Say(State switch
            {
                PartState.Critical => "Conferi tudo de novo. O disco continua em risco.",
                PartState.Attention => "Conferi tudo de novo. Há algo para você ver.",
                PartState.Good => "Conferi tudo de novo. Está tudo bem.",
                _ => "Conferi, mas as peças não informaram a saúde.",
            });
        }
        finally
        {
            IsChecking = false;
        }
    }

    private bool CanCheck => !IsChecking;

    [RelayCommand]
    private void DismissStatus() => StatusText = null;

    [RelayCommand]
    private void Navigate(string key) => NavigateRequested?.Invoke(this, key);

    [RelayCommand]
    private void Open()
    {
        Tab = HardwareTab.Health;
        NavigateRequested?.Invoke(this, "saude");
    }

    partial void OnNotifyProblemsChanged(bool value)
    {
        if (_settings.Current.NotifyHardware != value)
        {
            _settings.Update(s => s with { NotifyHardware = value });
        }
    }

    private void Say(string text, bool error = false)
    {
        // Limpa antes: repetir o mesmo texto também precisa aparecer.
        StatusText = null;
        StatusIsError = error;
        StatusText = text;
    }

    private void OnUpdated(object? sender, HardwareSnapshot snapshot) => Application.Current?.Dispatcher.BeginInvoke(() =>
    {
        Render(snapshot);
        if (_active)
        {
            RenderSpecs();
            if (Tab == HardwareTab.History)
            {
                RenderHistory();
            }
        }
    });

    private void Render(HardwareSnapshot snapshot)
    {
        var before = _snapshot.DiskState;
        _snapshot = snapshot;
        HasData = snapshot.HasData;
        State = snapshot.State;
        OnPropertyChanged(nameof(HeroMood));
        RenderHero(snapshot);
        RenderStrip(snapshot);
        if (HasData)
        {
            RenderCards(snapshot);
            Heat.Sync(HeatRows(snapshot));
            Signals.Sync(SignalRows(snapshot));
            CheckedText = $"Conferido {HardwareText.When(snapshot.When, _time.GetLocalNow()).Replace(",", " às", StringComparison.Ordinal)}. Tudo fica só no seu PC.";
        }

        if (before != snapshot.DiskState)
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void RenderHero(HardwareSnapshot snapshot)
    {
        (Headline, Explanation) = HasData
            ? HardwareText.Summary(snapshot)
            : ("Conferindo as peças", "Pergunto a cada disco, à placa de vídeo e ao Windows como eles estão. Leva alguns segundos.");
        RenderRescue(snapshot);
        Highlights.Sync(HasData ? HighlightFacts(snapshot) : []);
    }

    private static List<HardwareFact> HighlightFacts(HardwareSnapshot snapshot)
    {
        var hottest = snapshot.HottestDisk;
        var heat = new HardwareFact("disco mais quente", hottest?.Reading?.TemperatureC is { } c ? HardwareText.Degrees(c) : None,
            hottest is not null && hottest.Verdict.Issues.Contains(DiskIssue.Hot) ? ProtectionTone.Warning : ProtectionTone.Neutral);
        var errors = snapshot.Signals.IsAvailable ? snapshot.Signals.Count(SignalKind.DiskError) : (int?)null;
        var events = new HardwareFact(errors == 1 ? "erro de disco" : "erros de disco", errors switch { null => None, 0 => "Nenhum", { } n => $"{n}" }, errors > 0 ? ProtectionTone.Warning : ProtectionTone.Neutral);
        if (snapshot.WorstDisk is { Verdict.State: PartState.Critical, Reading: { PendingSectors: { } pending, ReallocatedSectors: { } moved } })
        {
            return
            [
                new("setores com defeito", HardwareText.Count(pending), pending > 0 ? ProtectionTone.Danger : ProtectionTone.Neutral),
                new("setores trocados", HardwareText.Count(moved), moved > 0 ? ProtectionTone.Danger : ProtectionTone.Neutral),
                heat,
                events,
            ];
        }

        var life = snapshot.MostWornDisk?.Reading?.LifePercent;
        var gpu = snapshot.Gpus.Where(g => g.TemperatureC is not null).MaxBy(g => g.TemperatureC);
        var cpu = snapshot.Processor is { TemperatureC: { } degrees } processor
            ? new HardwareFact("processador", HardwareText.Degrees(degrees), processor.IsHot ? ProtectionTone.Warning : ProtectionTone.Neutral)
            : null;
        var graphics = new HardwareFact("placa de vídeo", gpu is null ? None : HardwareText.Degrees(gpu.TemperatureC), gpu?.State == PartState.Attention ? ProtectionTone.Warning : ProtectionTone.Neutral);

        // São quatro lugares: com o processador, os erros de disco só entram quando há algum.
        return
        [
            life is null ? new(snapshot.Disks.Count == 1 ? "disco conferido" : "discos conferidos", $"{snapshot.Disks.Count}") : new("de vida no SSD", $"{life}%", life <= 100 - DiskAssessment.WornAtUsedPercent ? ProtectionTone.Warning : ProtectionTone.Neutral),
            heat,
            cpu ?? graphics,
            cpu is null || errors > 0 ? events : graphics,
        ];
    }

    private void RenderStrip(HardwareSnapshot snapshot)
    {
        Tone = HasData ? HardwareTones.Of(snapshot.State) : ProtectionTone.Neutral;
        if (!HasData)
        {
            (StripTitle, StripText, Badge, StripFacts) = ("Saúde das peças", "Conferindo os discos e a placa de vídeo", "Conferindo", []);
            return;
        }

        if (snapshot.WorstDisk is { Verdict.State: PartState.Critical } bad)
        {
            (StripTitle, StripText, Badge, StripFacts) = ($"{HardwareText.Place(bad.Disk)} pode falhar", "Copie seus arquivos hoje. Veja o que fazer", "Urgente", []);
            return;
        }

        StripTitle = "Saúde das peças";
        StripText = snapshot.State == PartState.Good ? "Discos e outras peças sem problemas" : Headline;
        Badge = snapshot.State switch { PartState.Good => "Tudo certo", PartState.Attention => "Atenção", _ => "Sem leitura" };
        var facts = new List<HardwareFact>();
        if (snapshot.MostWornDisk?.Reading?.LifePercent is { } life)
        {
            facts.Add(new HardwareFact("de vida", $"{life}%"));
        }

        if (snapshot.HottestDisk?.Reading?.TemperatureC is { } heat)
        {
            facts.Add(new HardwareFact("no disco", HardwareText.Degrees(heat)));
        }

        if (snapshot.Processor?.TemperatureC is { } degrees)
        {
            facts.Add(new HardwareFact("no processador", HardwareText.Degrees(degrees)));
        }

        StripFacts = facts;
    }

    private void RenderCards(HardwareSnapshot snapshot)
    {
        var cards = snapshot.Disks.OrderByDescending(d => d.Verdict.State >= PartState.Attention ? d.Verdict.State : PartState.Good).ThenBy(d => d.Disk.IsExternal).ThenBy(d => d.Disk.Number)
            .Select(DiskCard).ToList();
        if (snapshot.Battery is { } battery)
        {
            cards.Add(BatteryCard(battery));
        }

        Cards.Sync(cards);
        CardsTitle = snapshot.Battery is null ? "Discos" : "Discos e bateria";
        CardsNote = snapshot.DiskState >= PartState.Attention && snapshot.Disks.Count > 1 ? "O que precisa de você vem primeiro" : "Lido direto de cada disco";
    }

    private static PartCard DiskCard(DiskStatus status)
    {
        var (disk, reading, issues) = (status.Disk, status.Reading, status.Verdict.Issues);
        var hdd = disk.Kind == DiskKind.Hdd;
        var bad = status.Verdict.State == PartState.Critical ? ProtectionTone.Danger : ProtectionTone.Warning;
        var facts = new List<HardwareFact>
        {
            new("Temperatura", status.Asleep ? "Em repouso" : HardwareText.Degrees(reading?.TemperatureC), issues.Contains(DiskIssue.Hot) ? ProtectionTone.Warning : ProtectionTone.Neutral),
            new("Tempo ligado", HardwareText.Hours(reading?.PowerOnHours)),
        };
        if (hdd)
        {
            facts.Add(new("Setores trocados", HardwareText.Count(reading?.ReallocatedSectors), reading?.ReallocatedSectors > 0 ? bad : ProtectionTone.Neutral));
            facts.Add(new("Setores com defeito", HardwareText.Count(reading?.PendingSectors), reading?.PendingSectors > 0 ? bad : ProtectionTone.Neutral));
        }
        else
        {
            facts.Add(new("Dados gravados", HardwareText.Written(reading?.WrittenBytes)));
            facts.Add(new("Erros de leitura", HardwareText.Count(reading?.MediaErrors), reading?.MediaErrors > 0 ? bad : ProtectionTone.Neutral));
        }

        var life = hdd ? null : reading?.LifePercent;
        var (text, label) = life is { } percent ? ($"{percent}%", "de vida")
            : reading?.HasData != true ? (None, "sem leitura")
            : hdd ? ("HD", "sem desgaste")
            : ("SSD", "vida não informada");
        return new PartCard(text, label, life ?? 0, HardwareText.Name(disk), HardwareText.Where(disk), HardwareText.Badge(status), HardwareTones.Of(status.Verdict.State), facts, HardwareText.Explain(status))
        {
            RingTone = issues.Contains(DiskIssue.Worn) ? ProtectionTone.Warning : ProtectionTone.Good,
            ShowProcesses = status.Verdict.Main == DiskIssue.Hot,
        };
    }

    private static PartCard BatteryCard(BatteryStatus battery) => new(
        battery.HealthPercent is { } health ? $"{health}%" : None,
        battery.HealthPercent is null ? "sem leitura" : "da original",
        battery.HealthPercent ?? 0,
        "Bateria",
        "Do notebook",
        battery.State switch { PartState.Good => "Tudo certo", PartState.Attention => "Perdeu carga", _ => "Sem leitura" },
        HardwareTones.Of(battery.State),
        [
            new("Carga cheia hoje", Core.Specs.SpecBuilder.WattHours(battery.FullMilliwattHours) ?? HardwareText.Unknown),
            new("Quando nova", Core.Specs.SpecBuilder.WattHours(battery.DesignedMilliwattHours) ?? HardwareText.Unknown),
            new("Ciclos", battery.Cycles is > 0 ? $"{battery.Cycles}" : HardwareText.Unknown),
            new("Carga agora", HardwareText.Percent(battery.ChargePercent)),
        ],
        battery.State == PartState.Attention ? "Ela guarda bem menos do que quando nova. O notebook funciona normal na tomada." : string.Empty)
    {
        RingTone = battery.State == PartState.Attention ? ProtectionTone.Warning : ProtectionTone.Good,
    };

    private static List<HeatRow> HeatRows(HardwareSnapshot snapshot)
    {
        var rows = new List<HeatRow>();
        if (snapshot.Processor is { } processor)
        {
            rows.Add(Row(LineIconKind.Chip, "Processador", processor.TemperatureC, processor.Limit, HardwareText.Explain(processor)) with { Action = HeatAction(processor) });
        }

        foreach (var disk in snapshot.Disks)
        {
            rows.Add(disk.Asleep
                ? new HeatRow(LineIconKind.Disk, HardwareText.Name(disk.Disk), "Parado para economizar energia", "Em repouso", 0, ProtectionTone.Neutral)
                : Row(LineIconKind.Disk, HardwareText.Name(disk.Disk), disk.Reading?.TemperatureC, disk.HotAtC, "Este disco não informa a temperatura"));
        }

        foreach (var gpu in snapshot.Gpus)
        {
            rows.Add(Row(LineIconKind.Gpu, gpu.Name, gpu.TemperatureC, gpu.Limit, "Comum em vídeo integrado ao processador"));
        }

        return rows;

        static HeatRow Row(LineIconKind icon, string name, int? now, int limit, string silent) => now is { } celsius
            ? new HeatRow(icon, name, $"Normal até {HardwareText.Degrees(limit - 1)}", HardwareText.Degrees(celsius), Math.Clamp(80.0 * celsius / limit, 4, 100), celsius >= limit ? ProtectionTone.Warning : ProtectionTone.Good)
            : new HeatRow(icon, name, silent, HardwareText.Unknown, 0, ProtectionTone.Neutral);
    }

    private List<HardwareRow> SignalRows(HardwareSnapshot snapshot)
    {
        var now = _time.GetLocalNow();
        return
        [
            Row(0, LineIconKind.Power, "Desligamentos inesperados", "O PC sempre desligou direito", "Nenhum", SignalKind.UnexpectedShutdown),
            Row(1, LineIconKind.BlueScreen, "Telas azuis", "O Windows não travou", "Nenhuma", SignalKind.BlueScreen),
            Row(2, LineIconKind.Disk, "Erros de disco", "Nenhuma falha de leitura ou gravação", "Nenhum", SignalKind.DiskError),
            Row(3, LineIconKind.Chip, "Erros de peças", "Processador, memória e placas sem falhas", "Nenhum", SignalKind.ProcessorError, SignalKind.MemoryError, SignalKind.BoardError),
        ];

        HardwareRow Row(int index, LineIconKind icon, string title, string fine, string none, params SignalKind[] kinds)
        {
            var signals = snapshot.Signals;
            var count = signals.Count(kinds);
            return !signals.IsAvailable ? new HardwareRow(icon, title, "O registro do Windows não respondeu", "Sem leitura", ProtectionTone.Neutral, index)
                : count == 0 ? new HardwareRow(icon, title, fine, none, ProtectionTone.Good, index)
                : new HardwareRow(icon, title, HardwareText.LastSignal(signals.Last(kinds)!, now, snapshot.Disks), count.ToString("N0", s_culture), ProtectionTone.Warning, index);
        }
    }
}
