using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Controls;
using Clarion.App.Services;
using Clarion.Core.Platform;
using Clarion.Core.Security;

namespace Clarion.App.ViewModels;

/// <summary>As cores do cartão.</summary>
public enum ProtectionTone
{
    Neutral,
    Good,
    Busy,
    Warning,
    Danger,
}

/// <summary>Uma linha curta do cartão (ex.: "Lista de vírus: atualizada hoje").</summary>
public sealed record ProtectionFact(string Glyph, string Label, string Value);

/// <summary>O cartão Proteção da página inicial.</summary>
public sealed partial class ProtectionViewModel : ObservableObject
{
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");

    private readonly ProtectionService _service;
    private readonly DialogService _dialogs;
    private readonly IElevation _elevation;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Stopwatch _elapsed = new();
    private ScanKind _scanKind;

    public ProtectionViewModel(ProtectionService service, DialogService dialogs, IElevation elevation)
    {
        _service = service;
        _dialogs = dialogs;
        _elevation = elevation;
        _service.Changed += (_, _) => Render();
        _clock.Tick += (_, _) => Title = ScanTitle();
        Render();
    }

    public event EventHandler<string>? NavigateRequested;

    [ObservableProperty]
    public partial ProtectionState State { get; set; }

    [ObservableProperty]
    public partial ProtectionTone Tone { get; set; }

    [ObservableProperty]
    public partial MascotMood Mood { get; set; } = MascotMood.Guarding;

    [ObservableProperty]
    public partial string Badge { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Detail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<ProtectionFact> Facts { get; set; } = [];

    /// <summary>Texto do botão que resolve a situação; vazio quando não há o que resolver.</summary>
    [ObservableProperty]
    public partial string ActionText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanQuickCommand), nameof(ScanFullCommand))]
    public partial bool IsScanning { get; set; }

    /// <summary>Com outro antivírus, o Defender não verifica: os botões dele saem.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanQuickCommand), nameof(ScanFullCommand))]
    public partial bool CanUseDefender { get; set; }

    [ObservableProperty]
    public partial string? StatusText { get; set; }

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    /// <summary>O interruptor do cartão. Ligado quer dizer que o Clarion está vigiando.</summary>
    public bool IsOn => !_service.IsPaused;

    public Task RefreshAsync() => _service.RefreshAsync();

    [RelayCommand]
    private void Toggle()
    {
        if (!IsOn)
        {
            _service.TurnOn();
            Show("Proteção do Clarion ligada.");
        }
        else if (_dialogs.AskPause(_service.AntivirusState == ProtectionState.Protected) is { } mode)
        {
            _service.TurnOff(mode);
        }

        OnPropertyChanged(nameof(IsOn)); // o interruptor muda no clique; isto o devolve ao estado real
    }

    [RelayCommand]
    private void RunAction()
    {
        if (State is ProtectionState.Paused or ProtectionState.TurnedOff)
        {
            Toggle();
            return;
        }

        OpenWindowsSecurity();
    }

    private bool CanScan() => !IsScanning && CanUseDefender;

    [RelayCommand(CanExecute = nameof(CanScan))]
    private Task ScanQuickAsync() => ScanAsync(ScanKind.Quick);

    [RelayCommand(CanExecute = nameof(CanScan))]
    private Task ScanFullAsync() => ScanAsync(ScanKind.Full);

    [RelayCommand]
    private void CancelScan()
    {
        if (!DefenderScanner.RequestCancel())
        {
            Show("A verificação continua. O Windows não recebeu o pedido para parar.", error: true);
        }
    }

    [RelayCommand]
    private void OpenWindowsSecurity()
    {
        try
        {
            Process.Start(new ProcessStartInfo("windowsdefender://threat/") { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception)
        {
            Show("Não consegui abrir a Segurança do Windows. Procure por ela no Menu Iniciar.", error: true);
        }
    }

    [RelayCommand]
    private void Navigate(string key) => NavigateRequested?.Invoke(this, key);

    /// <summary>Copia o que o Windows respondeu, para conferir o que funciona neste PC.</summary>
    [RelayCommand]
    private async Task CopyReportAsync()
    {
        await _service.RefreshAsync();
        if (_service.Reading is not { } reading)
        {
            return;
        }

        var state = _service.State;
        var report = await Task.Run(() => ProtectionReport.Build(reading, state, _elevation));
        try
        {
            Clipboard.SetText(report);
            Show("Diagnóstico copiado. É só colar na conversa.");
        }
        catch (COMException)
        {
            Show("Outro programa está usando a área de transferência. Tente de novo.", error: true);
        }
    }

    [RelayCommand]
    private void DismissStatus() => StatusText = null;

    private async Task ScanAsync(ScanKind kind)
    {
        _scanKind = kind;
        var started = DateTimeOffset.Now;
        IsScanning = true;
        _elapsed.Restart();
        _clock.Start();
        Render();
        ScanOutcome outcome;
        try
        {
            outcome = await DefenderScanner.ScanAsync(kind);
        }
        finally
        {
            _clock.Stop();
            _elapsed.Stop();
            IsScanning = false;
        }

        await _service.RefreshAsync();
        var found = outcome is ScanOutcome.Declined or ScanOutcome.NotAvailable
            ? null
            : await Task.Run(() => DefenderSource.CountDetectionsSince(started));
        var pending = _service.Reading?.Threats?.Count ?? 0;
        switch (outcome)
        {
            case ScanOutcome.Declined:
                Show("A verificação não começou. O Defender precisa da permissão de administrador.", error: true);
                break;
            case ScanOutcome.NotAvailable:
                Show("Não encontrei o Defender neste PC. Tente pela Segurança do Windows.", error: true);
                break;
            case var _ when pending > 0:
                Show(pending == 1 ? "O Defender achou 1 ameaça que precisa de você." : $"O Defender achou {pending} ameaças que precisam de você.", error: true);
                break;
            case ScanOutcome.NeedsAttention:
                Show("A verificação parou antes de terminar ou deixou algo pendente. Veja na Segurança do Windows.", error: true);
                break;
            case var _ when found > 0:
                Show(found == 1 ? "O Defender achou 1 ameaça e já tratou." : $"O Defender achou {found} ameaças e já tratou.");
                break;
            case var _ when found == 0:
                Show("Verificação concluída. Nenhuma ameaça conhecida encontrada.");
                break;
            default:
                Show("Verificação concluída.");
                break;
        }
    }

    private void Show(string text, bool error = false)
    {
        StatusText = null;
        StatusIsError = error;
        StatusText = text;
    }

    private string ScanTitle() => _elapsed.Elapsed.TotalHours >= 1
        ? $"Verificando há {(int)_elapsed.Elapsed.TotalHours} h {_elapsed.Elapsed.Minutes} min"
        : _elapsed.Elapsed.TotalMinutes >= 1
            ? $"Verificando há {_elapsed.Elapsed.Minutes} min {_elapsed.Elapsed.Seconds} s"
            : $"Verificando há {_elapsed.Elapsed.Seconds} s";

    private void Render()
    {
        State = _service.State;
        OnPropertyChanged(nameof(IsOn));
        CanUseDefender = _service.Reading?.Defender is { AntivirusEnabled: true, IsPassive: false };
        Facts = BuildFacts();
        if (IsScanning)
        {
            (Tone, Mood, Badge, Title, Detail, ActionText) = (
                ProtectionTone.Busy, MascotMood.Searching, "Verificando", ScanTitle(),
                _scanKind == ScanKind.Full
                    ? "O Defender está olhando todos os discos. Pode levar horas."
                    : "Pode continuar usando o PC. Eu aviso aqui quando terminar.",
                string.Empty);
            return;
        }

        // Pausado, o texto sobre o antivírus só aparece se ele respondeu que está ligado.
        var antivirusOn = _service.AntivirusState is ProtectionState.Protected or ProtectionState.Outdated or ProtectionState.OtherAntivirus
            ? " O antivírus do Windows continua ligado."
            : string.Empty;
        var threats = _service.Reading?.Threats ?? [];
        (Tone, Mood, Badge, Title, Detail, ActionText) = State switch
        {
            ProtectionState.Protected => (ProtectionTone.Good, MascotMood.Guarding, "Protegido", "Proteção em dia",
                _service.Reading?.Threats is null ? "O Defender está ligado e atualizado." : "O Defender está ligado e não há ameaça pendente.", string.Empty),
            ProtectionState.Outdated => (ProtectionTone.Warning, MascotMood.Worried, "Desatualizado", "Lista de vírus antiga",
                "O Defender está ligado, mas faz mais de 7 dias que não recebe novidades.", "Atualizar no Windows"),
            ProtectionState.ThreatFound => (ProtectionTone.Danger, MascotMood.Worried, threats.Count == 1 ? "1 ameaça" : $"{threats.Count} ameaças",
                threats.Count == 1 ? "1 ameaça encontrada" : $"{threats.Count} ameaças encontradas",
                threats is [{ FileName: { } file }, ..] ? $"{file}. Não abra o arquivo até resolver." : "Veja na Segurança do Windows o que fazer.",
                "Resolver no Windows"),
            ProtectionState.AntivirusOff => (ProtectionTone.Danger, MascotMood.Worried, "Desligado", "O antivírus está desligado",
                "Nada está olhando o que você abre. Ligue de novo para voltar a ter proteção contra vírus.", "Abrir Segurança do Windows"),
            ProtectionState.OtherAntivirus => (ProtectionTone.Good, MascotMood.Guarding, "Outro antivírus", "Outro antivírus cuida daqui",
                "Vírus ficam com ele. O Clarion continua de olho no que passa a abrir com o Windows.", string.Empty),
            ProtectionState.Paused => (ProtectionTone.Warning, MascotMood.Sleeping, "Pausada",
                _service.Pause.Until is { } until ? $"Pausada até {until.ToLocalTime():HH:mm}" : "Pausada até reiniciar",
                $"O Clarion não está vigiando nem avisando.{antivirusOn}", "Ligar agora"),
            ProtectionState.TurnedOff => (ProtectionTone.Neutral, MascotMood.Sleeping, "Desligada", "Você desligou a proteção",
                $"O Clarion não está vigiando nem avisando.{antivirusOn}", "Ligar de novo"),
            _ when _service.Reading is null => (ProtectionTone.Neutral, MascotMood.Searching, "Conferindo", "Conferindo a proteção",
                "Perguntando ao Windows como está o antivírus.", string.Empty),
            _ when _service.Reading.WindowsHealth == AntivirusHealth.Good => (ProtectionTone.Neutral, MascotMood.Guarding, "Sem detalhes", "Há um antivírus ligado",
                "O Windows diz que está tudo certo, mas não consegui ler os detalhes.", "Abrir Segurança do Windows"),
            _ => (ProtectionTone.Neutral, MascotMood.Worried, "Sem resposta", "Não consegui conferir",
                "O Windows não informou a situação do antivírus. Dá para ver direto na Segurança do Windows.", "Abrir Segurança do Windows"),
        };
    }

    private List<ProtectionFact> BuildFacts()
    {
        if (_service.Reading?.Defender is not { AntivirusEnabled: true, IsPassive: false } defender)
        {
            return [];
        }

        List<ProtectionFact> facts = [];
        if (defender.RealTimeEnabled is { } realTime)
        {
            facts.Add(new("\uEA18", "Microsoft Defender:", realTime ? "ligado" : "sem tempo real"));
        }

        if (defender.SignaturesUpdated is { } updated)
        {
            facts.Add(new("\uE72C", "Lista de vírus:", $"atualizada {Day(updated)}"));
        }

        facts.Add(new("\uE823", "Última verificação:", defender.LastScan is { } scan
            ? $"{Day(scan)}, {scan.ToLocalTime():HH:mm}"
            : "nenhuma registrada"));
        return facts;
    }

    private static string Day(DateTimeOffset date)
    {
        var day = date.ToLocalTime().Date;
        return (DateTime.Today - day).Days switch
        {
            0 => "hoje",
            1 => "ontem",
            _ => day.ToString("d 'de' MMMM", s_culture),
        };
    }
}
