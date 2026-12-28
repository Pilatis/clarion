using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Controls;
using Clarion.App.Services;
using Clarion.App.Services.Connection;
using Clarion.Core.Network;

namespace Clarion.App.ViewModels;

/// <summary>
/// Página Conexão: testa por trecho, otimiza com um clique e mostra o resultado. As partes de
/// otimizar e reparar estão em ConnectionViewModel.Actions.cs; apps, em ConnectionViewModel.Live.cs; histórico, em ConnectionViewModel.History.cs.
/// </summary>
public sealed partial class ConnectionViewModel : ObservableObject, IDisposable
{
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly TimeSpan s_routerTime = TimeSpan.FromSeconds(7);
    private static readonly TimeSpan s_pathTime = TimeSpan.FromSeconds(10);

    private readonly IConnectionProbe _probe;
    private readonly INetworkChanges _changes;
    private readonly IInternetPause _pause;
    private readonly IAppTrafficSource _traffic;
    private readonly ConnectionMonitor _monitor;
    private readonly ConnectionStore _store;
    private readonly SettingsService _settings;
    private readonly DialogService _dialogs;
    private readonly AppIconService _icons;
    private readonly TimeProvider _time;
    private readonly DispatcherTimer _countdown = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly Stopwatch _elapsed = new();
    private TimeSpan _estimate;
    private CancellationTokenSource? _cancel;

    private AdapterInfo? _adapter;
    private PathReading? _reading;
    private DateTimeOffset? _testedAt;
    private DropCause? _down;
    private WifiSignal? _signal;
    private NetworkOptions? _options;
    private IReadOnlyList<DnsTiming> _dns = [];

    public ConnectionViewModel(IConnectionProbe probe, INetworkChanges changes, IInternetPause pause, IAppTrafficSource traffic, ConnectionMonitor monitor,
        ConnectionStore store, SettingsService settings, DialogService dialogs, AppIconService icons, TimeProvider time)
    {
        _probe = probe;
        _changes = changes;
        _pause = pause;
        _traffic = traffic;
        _monitor = monitor;
        _store = store;
        _settings = settings;
        _dialogs = dialogs;
        _icons = icons;
        _time = time;
        NotifyDrops = settings.Current.NotifyDrops;
        _countdown.Tick += (_, _) => RenderCountdown();
        _live.Tick += (_, _) => RefreshLive();
        monitor.Glanced += OnGlanced;
        monitor.GameChanged += OnGameChanged;
        monitor.WentDown += OnWentDown;
        monitor.CameBack += OnCameBack;
        Render();
    }

    /// <summary>Algo demorado terminou: a bandeja avisa se a janela não estiver na frente.</summary>
    public event EventHandler<string>? Finished;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSwitches))]
    public partial ConnectionTab Tab { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWorking), nameof(ShowSwitches), nameof(WorkTitle), nameof(WorkSubtitle), nameof(StopText))]
    [NotifyCanExecuteChangedFor(nameof(TestCommand), nameof(AskOptimizeCommand), nameof(AskRepairCommand), nameof(RunPrimaryCommand), nameof(UndoCommand), nameof(CompareDnsCommand))]
    public partial ConnectionWork Work { get; set; }

    public bool IsWorking => Work != ConnectionWork.None;

    /// <summary>Copiar e avisar quedas só aparecem no Histórico.</summary>
    public bool ShowSwitches => Tab == ConnectionTab.History && !IsWorking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDialogOpen))]
    public partial ConnectionDialog Dialog { get; set; }

    public bool IsDialogOpen => Dialog != ConnectionDialog.None;

    [ObservableProperty]
    public partial string? StatusText { get; set; }

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    // ---------- Topo ----------

    [ObservableProperty]
    public partial MascotMood Mood { get; set; } = MascotMood.Pointing;

    [ObservableProperty]
    public partial string Headline { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Explanation { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrimaryText), nameof(PrimaryIcon), nameof(ShowTest), nameof(ShowRepair), nameof(ShowOptimize), nameof(ShowHistory))]
    public partial ConnectionAction Primary { get; set; }

    public string PrimaryText => Primary switch
    {
        ConnectionAction.Optimize => "Otimizar agora",
        ConnectionAction.Repair => "Reparar agora",
        ConnectionAction.Support => "Copiar para o suporte",
        _ => HasResult ? "Testar de novo" : "Testar conexão",
    };

    public LineIconKind PrimaryIcon => Primary switch
    {
        ConnectionAction.Optimize => LineIconKind.Bolt,
        ConnectionAction.Repair => LineIconKind.Wrench,
        ConnectionAction.Support => LineIconKind.Copy,
        _ => LineIconKind.Pulse,
    };

    public bool ShowTest => Primary != ConnectionAction.Test;

    public bool ShowRepair => Primary != ConnectionAction.Repair;

    public bool ShowOptimize => Primary != ConnectionAction.Optimize && Planned.Count > 0;

    public bool ShowHistory => Primary == ConnectionAction.Support;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrimaryText))]
    public partial bool HasResult { get; set; }

    [ObservableProperty]
    public partial string PingText { get; set; } = "–";

    [ObservableProperty]
    public partial string JitterText { get; set; } = "–";

    [ObservableProperty]
    public partial string LossText { get; set; } = "–";

    [ObservableProperty]
    public partial string SignalText { get; set; } = "–";

    [ObservableProperty]
    public partial string SignalLabel { get; set; } = "sinal do Wi-Fi";

    [ObservableProperty]
    public partial ProtectionTone PingTone { get; set; }

    [ObservableProperty]
    public partial ProtectionTone JitterTone { get; set; }

    [ObservableProperty]
    public partial ProtectionTone LossTone { get; set; }

    [ObservableProperty]
    public partial ProtectionTone SignalTone { get; set; }

    [ObservableProperty]
    public partial SegmentState RouterState { get; set; }

    [ObservableProperty]
    public partial SegmentState OperatorState { get; set; }

    [ObservableProperty]
    public partial SegmentState InternetState { get; set; }

    [ObservableProperty]
    public partial string RouterText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string OperatorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string InternetText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<ImproveRow> Improvements { get; set; } = [];

    [ObservableProperty]
    public partial string TestedText { get; set; } = string.Empty;

    // ---------- Andamento ----------

    public ObservableCollection<ConnectionStep> Steps { get; } = [];

    [ObservableProperty]
    public partial string RemainingText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double WorkPercent { get; set; }

    public string WorkTitle => Work switch
    {
        ConnectionWork.Optimizing => "Otimizando a conexão",
        ConnectionWork.Repairing => "Reparando a conexão",
        _ => "Testando a conexão",
    };

    public string WorkSubtitle => Work switch
    {
        ConnectionWork.Optimizing => "Não precisa fazer nada. A Clari avisa quando terminar.",
        ConnectionWork.Repairing => "A internet pode cair por alguns segundos.",
        _ => "Leva uns 30 segundos. Pode continuar usando a internet.",
    };

    public string WorkNote => Work switch
    {
        ConnectionWork.Optimizing => "Um ajuste por vez, para saber qual ajudou.",
        ConnectionWork.Repairing => "Do mais leve para o mais forte. Paro assim que a internet voltar.",
        _ => "O teste só mede. Ele não muda nada no PC.",
    };

    public string StopText => Work switch
    {
        ConnectionWork.Optimizing => "Parar e desfazer",
        ConnectionWork.Repairing => "Parar",
        _ => "Cancelar",
    };

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StopWorkCommand))]
    public partial bool IsStopping { get; set; }

    private bool CanStart => !IsWorking;

    /// <summary>Já testou uma vez nesta abertura do app.</summary>
    public bool Tested => _testedAt is not null;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task TestAsync()
    {
        CloseDialog();
        SetSteps(
            new ConnectionStep(LineIconKind.Router, "Do PC até o roteador", "Vendo se o Wi-Fi ou o cabo responde bem", 0),
            new ConnectionStep(LineIconKind.Tower, "Até a operadora e a internet", "Mede a resposta e o que se perde no caminho", 1),
            new ConnectionStep(LineIconKind.Globe, "Velocidade para abrir sites", "Compara o seu DNS com três conhecidos", 2),
            new ConnectionStep(LineIconKind.Wifi, "Ajustes do Wi-Fi", "Sinal, frequência e economia de energia", 3));
        (RouterState, OperatorState, InternetState) = (SegmentState.Measuring, SegmentState.NotMeasured, SegmentState.NotMeasured);
        (RouterText, OperatorText, InternetText) = ("medindo", "na fila", "na fila");
        var token = BeginWork(ConnectionWork.Testing, TimeSpan.FromSeconds(26));
        try
        {
            Steps[0].Begin();
            var adapter = await Task.Run(_probe.FindAdapter, token);
            var near = await _probe.PingRouterAsync(adapter, s_routerTime, token);
            RouterState = Diagnosis.From(near with { OnlineWithoutPing = true }).Router;
            RouterText = near.Router.HasReplies ? ConnectionText.Ms(near.Router.AverageMs) : "sem resposta";
            Steps[0].Finish(Replies(near.Router));

            Steps[1].Begin();
            (OperatorState, InternetState) = (SegmentState.Measuring, SegmentState.Measuring);
            (OperatorText, InternetText) = ("medindo", "medindo");
            var reading = await _probe.PingPathAsync(adapter, s_pathTime, token);
            var diagnosis = Diagnosis.From(reading);
            (OperatorState, InternetState) = (diagnosis.Operator, diagnosis.Internet);
            (OperatorText, InternetText) = (string.Empty, string.Empty);
            Steps[1].Finish(Replies(reading.Internet));

            Steps[2].Begin();
            var dns = await _probe.TimeDnsAsync(adapter, token);
            Steps[2].Finish(dns is [{ Milliseconds: { } ms }, ..] ? $"O seu DNS responde em {ConnectionText.Ms(ms)}" : "O seu DNS não respondeu ao teste");

            Steps[3].Begin();
            var options = await _changes.ReadOptionsAsync(adapter, token);
            var signal = adapter is null ? null : await Task.Run(() => _probe.ReadSignal(adapter), token);
            Steps[3].Finish();
            WorkPercent = 100;
            await Task.Delay(400, token);

            (_adapter, _reading, _dns, _options, _signal, _testedAt) = (adapter, reading, dns, options, signal, _time.GetLocalNow());
            _down = null;
            Finished?.Invoke(this, "O teste da conexão terminou.");
        }
        catch (OperationCanceledException)
        {
            // Cancelado: fica o resultado anterior.
        }
        finally
        {
            EndWork();
        }
    }

    [RelayCommand(CanExecute = nameof(CanStopWork))]
    private void StopWork()
    {
        IsStopping = true;
        _cancel?.Cancel();
        if (Work == ConnectionWork.Optimizing)
        {
            RemainingText = "Desfazendo";
        }
    }

    private bool CanStopWork => !IsStopping;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task RunPrimaryAsync()
    {
        switch (Primary)
        {
            case ConnectionAction.Optimize:
                AskOptimize();
                break;
            case ConnectionAction.Repair:
                AskRepair();
                break;
            case ConnectionAction.Support:
                CopyReport();
                break;
            default:
                await TestCommand.ExecuteAsync(null);
                break;
        }
    }

    [RelayCommand]
    private void OpenTab(ConnectionTab tab) => Tab = tab;

    [RelayCommand]
    private void DismissStatus() => StatusText = null;

    [RelayCommand]
    private void CloseDialog() => Dialog = ConnectionDialog.None;

    public void Dispose()
    {
        _live.Stop();
        _countdown.Stop();
        _monitor.Glanced -= OnGlanced;
        _monitor.GameChanged -= OnGameChanged;
        _monitor.WentDown -= OnWentDown;
        _monitor.CameBack -= OnCameBack;
        _cancel?.Dispose();
    }

    private void Show(string text, bool error = false)
    {
        StatusIsError = error;
        StatusText = text;
    }

    private CancellationToken BeginWork(ConnectionWork work, TimeSpan estimate)
    {
        _cancel?.Dispose();
        _cancel = new CancellationTokenSource();
        _estimate = estimate;
        IsStopping = false;
        StatusText = null;
        WorkPercent = 0;
        _elapsed.Restart();
        Work = work;
        OnPropertyChanged(nameof(WorkNote));
        RenderCountdown();
        _countdown.Start();
        return _cancel.Token;
    }

    private void EndWork()
    {
        _countdown.Stop();
        Work = ConnectionWork.None;
        IsStopping = false;
        Render();
    }

    private void SetSteps(params ConnectionStep[] steps)
    {
        Steps.Clear();
        foreach (var step in steps)
        {
            Steps.Add(step);
        }
    }

    private void RenderCountdown()
    {
        if (IsStopping)
        {
            return;
        }

        var left = _estimate - _elapsed.Elapsed;
        RemainingText = left.TotalSeconds >= 2 ? $"Faltam {Math.Ceiling(left.TotalSeconds):0} s" : "Quase lá";

        // Chega perto do fim e espera: a barra nunca promete que acabou antes da hora.
        WorkPercent = Math.Min(97, 100 * _elapsed.Elapsed / _estimate);
    }

    private static string Replies(PingStats stats) => stats switch
    {
        { Sent: 0 } => "Não deu para medir",
        { HasReplies: false } => "Não respondeu ao teste",
        { Lost: 0 } => $"{stats.Received} respostas, nenhuma perdida",
        { Lost: 1 } => $"{stats.Received} respostas, 1 perdida",
        _ => $"{stats.Received} respostas, {stats.Lost} perdidas",
    };

    // ---------- Resultado ----------

    private void Render()
    {
        HasResult = _reading is not null && _down is null;
        if (_down is { } cause)
        {
            RenderDown(cause);
            return;
        }

        if (_reading is not { } reading)
        {
            Mood = MascotMood.Pointing;
            Headline = "Vamos ver onde a internet trava?";
            Explanation = "Testo o caminho do PC até a internet e mostro o que dá para melhorar. Leva uns 30 segundos.";
            Primary = ConnectionAction.Test;
            (RouterState, OperatorState, InternetState) = (SegmentState.NotMeasured, SegmentState.NotMeasured, SegmentState.NotMeasured);
            (RouterText, OperatorText, InternetText) = (string.Empty, string.Empty, string.Empty);
            TestedText = "O resultado fica só no seu PC.";
            Improvements = [];
            return;
        }

        var diagnosis = Diagnosis.From(reading);
        (RouterState, OperatorState, InternetState) = (diagnosis.Router, diagnosis.Operator, diagnosis.Internet);
        RouterText = UpTo(reading.Router);
        OperatorText = UpTo(reading.Operator);
        InternetText = UpTo(reading.Internet);

        var internet = reading.Internet;
        PingText = internet.HasReplies ? ConnectionText.Ms(internet.AverageMs) : "–";
        JitterText = internet.HasReplies ? ConnectionText.Ms(internet.JitterMs) : "–";
        LossText = internet.HasReplies ? ConnectionText.Percent(internet.LossPercent) : "–";
        PingTone = Mark(internet.HasReplies && internet.AverageMs > 70);
        JitterTone = Mark(internet.HasReplies && internet.JitterMs > 12);
        LossTone = Mark(internet.Lost > 1 && internet.LossPercent > 1);
        SignalText = !reading.IsWifi && reading.HasNetwork ? "Cabo" : _signal is { } s ? $"{s.QualityPercent}%" : "–";
        SignalLabel = !reading.IsWifi && reading.HasNetwork ? "ligado direto" : _signal?.Band is { } band ? $"sinal em {band}" : "sinal do Wi-Fi";
        SignalTone = Mark(_signal is { IsWeak: true });
        TestedText = internet.HasReplies
            ? $"Testado {When(_testedAt!.Value)}, com {internet.Sent} medidas até a internet. O resultado fica só no seu PC."
            : $"Testado {When(_testedAt!.Value)}. O resultado fica só no seu PC.";

        RenderImprovements(diagnosis.Verdict);
        RenderVerdict(diagnosis.Verdict, reading);
        OnPropertyChanged(nameof(ShowOptimize));
    }

    /// <summary>Caiu com o Clarion aberto: o teste de antes não vale mais.</summary>
    private void RenderDown(DropCause cause)
    {
        Mood = MascotMood.Worried;
        Headline = "A internet caiu agora";
        Explanation = $"{ConnectionText.Explain(cause)}. Tente o reparo, ou espere: a página muda sozinha quando voltar.";
        Primary = ConnectionAction.Repair;
        (RouterState, OperatorState, InternetState) = cause switch
        {
            DropCause.Operator => (SegmentState.Good, SegmentState.NoReply, SegmentState.NoReply),
            DropCause.Wifi or DropCause.Router => (SegmentState.NoReply, SegmentState.NotMeasured, SegmentState.NotMeasured),
            _ => (SegmentState.NotMeasured, SegmentState.NotMeasured, SegmentState.NoReply),
        };
        (RouterText, OperatorText, InternetText) = (string.Empty, string.Empty, string.Empty);
        TestedText = "O resultado fica só no seu PC.";
        Improvements = [];
        Planned.Clear();
        OnPropertyChanged(nameof(ShowOptimize));
    }

    private void RenderVerdict(Verdict verdict, PathReading reading)
    {
        var optimize = Planned.Count > 0 ? ConnectionAction.Optimize : ConnectionAction.Test;
        (Mood, Headline, Explanation, Primary) = verdict switch
        {
            Verdict.Great when _signal is { IsWeak: true } => (MascotMood.Happy, "Sua conexão está boa",
                "A resposta é rápida, mas o sinal do Wi-Fi está fraco. Chegar mais perto do roteador ajuda.", optimize),
            Verdict.Great => (MascotMood.Happy, "Sua conexão está ótima", "Resposta rápida e quase nada se perdeu. Pode ficar como está.", optimize),
            Verdict.LocalNetwork when reading.IsWifi => (MascotMood.Worried, "Seu Wi-Fi está segurando a conexão",
                InternetState == SegmentState.Good
                    ? "O atraso começa entre o PC e o roteador. Dali para fora está tudo bem."
                    : "O atraso já começa entre o PC e o roteador, e continua depois dele.", optimize),
            Verdict.LocalNetwork => (MascotMood.Worried, "O trecho até o roteador está lento",
                "Você está no cabo, então pode ser o próprio cabo ou o roteador. Trocar o cabo é o primeiro teste.", optimize),
            Verdict.Operator => (MascotMood.Worried, "O problema parece ser da operadora",
                "Até o roteador está tudo bem. O Clarion não consegue resolver isso, mas junta as provas.", ConnectionAction.Support),
            Verdict.OperatorDown => (MascotMood.Worried, "O roteador responde, mas a internet não",
                "Tente o reparo. Se não voltar, a falha é da operadora ou do modem.", ConnectionAction.Repair),
            Verdict.RouterDown => (MascotMood.Worried, "O roteador não responde",
                "Pode ser a rede do PC ou o roteador. Se o celular também está sem internet, é o roteador.", ConnectionAction.Repair),
            Verdict.NoNetwork => (MascotMood.Worried, "O PC está sem rede",
                "Conecte a um Wi-Fi ou ligue o cabo e teste de novo. Se o Wi-Fi sumiu da lista, tente o reparo.", ConnectionAction.Repair),
            _ => (MascotMood.Searching, "Não deu para conferir tudo",
                "Alguns roteadores e VPNs não respondem ao teste. A internet funciona, então não aponto culpado.", optimize),
        };
    }

    private void RenderImprovements(Verdict verdict)
    {
        Planned.Clear();
        List<ImproveRow> rows = [];
        void Add(LineIconKind icon, string title, string detail, string badge, ProtectionTone tone, bool stable = false, bool compare = false) =>
            rows.Add(new ImproveRow(icon, title, detail, badge, tone, rows.Count, stable, compare));

        const string will = "Vai otimizar", fine = "Tudo certo";
        var calm = verdict == Verdict.Great;
        var working = _reading is { } r && (r.Internet.HasReplies || r.OnlineWithoutPing);
        if (_adapter is { IsWifi: true })
        {
            var band = _options?.Band;
            if (_signal?.Band is { } now && !_signal.IsTwoPointFour)
            {
                Add(LineIconKind.Wifi, $"Rede de {now}", "Você já está na faixa que sofre menos interferência", fine, ProtectionTone.Good);
            }
            else if (_signal is { IsTwoPointFour: true } && calm)
            {
                Add(LineIconKind.Wifi, "Rede de 2,4 GHz", "É a mais disputada, mas aqui está respondendo bem", fine, ProtectionTone.Good);
            }
            else if (band is { AlreadyPrefersFive: false } && working)
            {
                Planned.Add(new OptimizeChoice(AdjustmentKind.PreferFiveGhz, LineIconKind.Wifi, "Preferir a rede de 5 GHz", "Menos interferência. Longe do roteador, o alcance é menor"));
                Add(LineIconKind.Wifi, "Trocar para a rede de 5 GHz", "A de 2,4 GHz sofre mais com interferência de outros aparelhos", will, ProtectionTone.Busy);
            }
            else if (_signal is { IsTwoPointFour: true })
            {
                Add(LineIconKind.Wifi, "Você está na rede de 2,4 GHz", band is null
                    ? "Este adaptador não me deixa escolher. Se o roteador tiver uma rede 5G, conecte nela"
                    : "O PC já prefere 5 GHz, mas não achou essa rede por perto", "Depende de você", ProtectionTone.Warning);
            }

            Add(LineIconKind.Game, "Ping estável", StablePingText(), string.Empty, ProtectionTone.Busy, stable: true);
        }

        if (_dns.Count > 0)
        {
            var current = _dns[0].Milliseconds;
            var better = DnsChoice.Better(_dns);
            if (_options is { ManagedNetwork: true })
            {
                Add(LineIconKind.Globe, "Abrir sites mais rápido", "Com VPN ou rede de empresa, é melhor deixar o DNS como está", fine, ProtectionTone.Good);
            }
            else if (better is { Provider: { } provider, Milliseconds: { } ms } && working)
            {
                var manual = _options is { ManualDns: true };
                var gain = current is { } mine ? $"{provider.Name} respondeu em {ConnectionText.Ms(ms)}. O seu leva {ConnectionText.Ms(mine)}" : $"O seu DNS não responde direito. {provider.Name} respondeu em {ConnectionText.Ms(ms)}";
                if (!manual)
                {
                    Planned.Add(new OptimizeChoice(AdjustmentKind.FastDns, LineIconKind.Globe, $"Usar o DNS {Of(provider)}", "Os sites começam a abrir antes. Não muda o ping do jogo"));
                }

                Add(LineIconKind.Globe, "Abrir sites mais rápido", manual ? gain + ". Você escolheu esse DNS, então só troco se você quiser" : gain,
                    manual ? string.Empty : will, ProtectionTone.Busy, compare: true);
            }
            else
            {
                Add(LineIconKind.Globe, "Abrir sites", current is { } mine ? $"O seu DNS responde em {ConnectionText.Ms(mine)}. Trocar não faria diferença" : "Não deu para medir o seu DNS",
                    current is null ? string.Empty : fine, ProtectionTone.Good, compare: _dns.Any(d => d.Milliseconds is not null));
            }
        }

        if (_options?.PowerLevel is { } level)
        {
            const string title = "Economia de energia do Wi-Fi";
            if (level == 0)
            {
                Add(LineIconKind.Bolt, title, "O Wi-Fi já está no desempenho máximo na tomada", fine, ProtectionTone.Good);
            }
            else if (calm)
            {
                Add(LineIconKind.Bolt, title, "Está ligada, mas não está atrapalhando", fine, ProtectionTone.Good);
            }
            else if (_options.PluggedIn && working)
            {
                Planned.Add(new OptimizeChoice(AdjustmentKind.WifiPower, LineIconKind.Bolt, "Wi-Fi no desempenho máximo", "Só com o PC na tomada. Na bateria, nada muda"));
                Add(LineIconKind.Bolt, title, "O Windows reduz o Wi-Fi para economizar. Na tomada, não precisa", will, ProtectionTone.Busy);
            }
            else
            {
                Add(LineIconKind.Bolt, title, "Só mexo nisso com o PC na tomada", "Na bateria", ProtectionTone.Neutral);
            }
        }

        Improvements = rows;
    }

    private static string Of(DnsProvider provider) => provider.Key switch
    {
        "cloudflare" => "da Cloudflare",
        "google" => "do Google",
        _ => $"da {provider.Name}",
    };

    private static ProtectionTone Mark(bool attention) => attention ? ProtectionTone.Warning : ProtectionTone.Neutral;

    private static string UpTo(PingStats stats) => stats.HasReplies ? $"{ConnectionText.Ms(stats.AverageMs)} até aqui" : string.Empty;

    private string When(DateTimeOffset at) => at.Date == _time.GetLocalNow().Date
        ? $"hoje às {at.ToString("HH:mm", s_culture)}"
        : $"em {at.ToString("dd/MM", s_culture)} às {at.ToString("HH:mm", s_culture)}";
}
