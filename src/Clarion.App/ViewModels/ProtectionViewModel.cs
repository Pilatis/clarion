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
using Clarion.Core.Startup;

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

/// <summary>
/// A proteção: a situação mostrada no cartão da página inicial e no topo da página Proteção. O resto da
/// página (abas, itens para revisar, quarentena) está em ProtectionViewModel.Page.cs.
/// </summary>
public sealed partial class ProtectionViewModel : ObservableObject
{
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");

    private readonly ProtectionService _service;
    private readonly DialogService _dialogs;
    private readonly IElevation _elevation;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Stopwatch _elapsed = new();
    private ScanKind _scanKind;
    private string? _scanPath;
    private DateTime _reviewed;

    public ProtectionViewModel(ProtectionService service, DialogService dialogs, IElevation elevation, AppIconService icons,
        IStartupPrograms startup, FileRecycler recycler)
    {
        _service = service;
        _dialogs = dialogs;
        _elevation = elevation;
        _icons = icons;
        _startup = startup;
        _recycler = recycler;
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
    [NotifyCanExecuteChangedFor(nameof(ScanQuickCommand), nameof(ScanFullCommand), nameof(ScanFileCommand), nameof(ScanFolderCommand), nameof(ScanItemCommand), nameof(UpdateSignaturesCommand), nameof(RemoveThreatsCommand), nameof(ScanOfflineCommand), nameof(RestoreCommand))]
    public partial bool IsScanning { get; set; }

    /// <summary>Com outro antivírus, o Defender não verifica: os botões dele saem.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanQuickCommand), nameof(ScanFullCommand), nameof(ScanFileCommand), nameof(ScanFolderCommand), nameof(ScanItemCommand), nameof(UpdateSignaturesCommand), nameof(RemoveThreatsCommand), nameof(ScanOfflineCommand), nameof(RestoreCommand))]
    public partial bool CanUseDefender { get; set; }

    [ObservableProperty]
    public partial string? StatusText { get; set; }

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    /// <summary>O interruptor do cartão. Ligado quer dizer que o Clarion está vigiando.</summary>
    public bool IsOn => !_service.IsPaused;

    /// <summary>Lê a situação de novo. De hora em hora, também procura o que vale perguntar.</summary>
    public async Task RefreshAsync()
    {
        await _service.RefreshAsync();
        if (IsOn && DateTime.UtcNow - _reviewed > TimeSpan.FromHours(1))
        {
            await ReviewAsync();
        }
    }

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

    /// <summary>O botão que resolve a situação atual, no cartão e na página.</summary>
    [RelayCommand]
    private async Task RunActionAsync()
    {
        switch (State)
        {
            case ProtectionState.Paused or ProtectionState.TurnedOff:
                Toggle();
                break;
            case ProtectionState.ThreatFound:
                OpenTab(ProtectionTab.Review);
                break;
            case ProtectionState.Outdated:
                await UpdateSignaturesCommand.ExecuteAsync(null);
                break;
            default:
                OpenWindowsSecurity(); // ligar o antivírus, o Windows só deixa por lá
                break;
        }
    }

    private bool CanScan() => !IsScanning && CanUseDefender;

    [RelayCommand(CanExecute = nameof(CanScan))]
    private Task ScanQuickAsync() => ScanAsync(ScanKind.Quick);

    [RelayCommand(CanExecute = nameof(CanScan))]
    private Task ScanFullAsync() => ScanAsync(ScanKind.Full);

    [RelayCommand]
    private async Task CancelScanAsync()
    {
        if (!await DefenderScanner.CancelAsync())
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
        var detections = _service.Detections;
        var report = await Task.Run(() => ProtectionReport.Build(reading, detections, state, _elevation));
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

    private async Task ScanAsync(ScanKind kind, string? path = null)
    {
        _scanKind = kind;
        _scanPath = path;
        var started = DateTimeOffset.Now;
        IsScanning = true;
        _elapsed.Restart();
        _clock.Start();
        Render();
        DefenderOutcome outcome;
        try
        {
            outcome = path is null ? await DefenderScanner.ScanAsync(kind) : await DefenderScanner.ScanPathAsync(path);
        }
        finally
        {
            _clock.Stop();
            _elapsed.Stop();
            IsScanning = false;
        }

        await _service.RefreshAsync();
        var (text, isError) = DescribeScan(outcome, started);
        Show(text, isError);
        if (outcome is DefenderOutcome.Done or DefenderOutcome.Failed)
        {
            _service.Log(ScanName(), text, isError);
        }
    }

    private (string Text, bool IsError) DescribeScan(DefenderOutcome outcome, DateTimeOffset started)
    {
        if (ExplainRefusal(outcome, "A verificação não começou.") is { } refusal)
        {
            return (refusal, true);
        }

        var pending = _service.Reading?.Threats?.Count ?? 0;
        if (pending > 0)
        {
            return (pending == 1 ? "O Defender achou 1 ameaça que precisa de você." : $"O Defender achou {pending} ameaças que precisam de você.", true);
        }

        if (outcome == DefenderOutcome.Failed)
        {
            return ("A verificação parou antes de terminar.", true);
        }

        return _service.Detections?.Count(d => d.When >= started) switch
        {
            null => ("Verificação concluída.", false),
            0 => ("Nenhuma ameaça conhecida encontrada.", false),
            1 => ("O Defender achou 1 ameaça e já tratou.", false),
            var found => ($"O Defender achou {found} ameaças e já tratou.", false),
        };
    }

    /// <summary>O texto quando o pedido nem começou; nulo quando começou.</summary>
    private static string? ExplainRefusal(DefenderOutcome outcome, string what) => outcome switch
    {
        DefenderOutcome.Declined => $"{what} O Defender precisa da permissão de administrador.",
        DefenderOutcome.NotAvailable => $"{what} Não encontrei o Defender neste PC.",
        _ => null,
    };

    private string ScanName() => _scanKind switch
    {
        ScanKind.Quick => "Verificação rápida",
        ScanKind.Full => "Verificação completa",
        _ => $"Verificação de {ShortName(_scanPath)}",
    };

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
                _scanKind switch
                {
                    ScanKind.Full => "O Defender está olhando todos os discos. Pode levar horas.",
                    ScanKind.Custom => $"O Defender está olhando {ShortName(_scanPath)}.",
                    _ => "Pode continuar usando o PC. Eu aviso aqui quando terminar.",
                },
                string.Empty);
            RenderPage();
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
                "O Defender está ligado, mas faz mais de 7 dias que não recebe novidades.", "Atualizar agora"),
            ProtectionState.ThreatFound => (ProtectionTone.Danger, MascotMood.Worried, threats.Count == 1 ? "1 ameaça" : $"{threats.Count} ameaças",
                threats.Count == 1 ? "1 ameaça encontrada" : $"{threats.Count} ameaças encontradas",
                threats is [{ FileName: { } file }, ..] ? $"{file}. Não abra o arquivo até resolver." : "Não abra arquivos suspeitos até resolver.",
                "Ver e resolver"),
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
        RenderPage();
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
