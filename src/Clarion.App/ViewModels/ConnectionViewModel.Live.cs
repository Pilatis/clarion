using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Controls;
using Clarion.App.Services.Connection;
using Clarion.Core.Network;
using Clarion.Core.Processes;

namespace Clarion.App.ViewModels;

/// <summary>O que muda sozinho com a página aberta: uso da internet, apps, Ping estável e histórico.</summary>
public sealed partial class ConnectionViewModel
{
    private const string WindowsServices = "svchost";
    private const int ChartPoints = 60;
    private const int MaximumApps = 12;

    private readonly DispatcherTimer _live = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<string, IReadOnlyList<string>> _paused = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _changing = new(StringComparer.OrdinalIgnoreCase);
    private AdapterInfo? _counted;
    private (long Down, long Up)? _bytes;
    private long _bytesAt;
    private double _speed;
    private double? _pingNow;
    private double? _fullPing;
    private int _ticks;
    private bool _refreshing;

    /// <summary>A página apareceu na tela.</summary>
    public async Task ActivateAsync()
    {
        _monitor.IsWatched = true;
        RenderHistory();
        _live.Start();
        CanSeeApps = await Task.Run(_traffic.StartListening);
    }

    public void Deactivate()
    {
        _monitor.IsWatched = false;
        _live.Stop();
        _bytes = null;
        _ = Task.Run(_traffic.StopListening);
    }

    // ---------- Usando a internet agora ----------

    [ObservableProperty]
    public partial bool CanSeeApps { get; set; } = true;

    [ObservableProperty]
    public partial string DownText { get; set; } = "0 Mb/s";

    [ObservableProperty]
    public partial string UpText { get; set; } = "0 Mb/s";

    [ObservableProperty]
    public partial double ChartMaximum { get; set; } = 1_000_000;

    public ObservableCollection<double> SpeedHistory { get; } = [];

    /// <summary>Aviso de internet cheia; vazio quando está tudo bem.</summary>
    [ObservableProperty]
    public partial string FullLineText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AppsTitle { get; set; } = "Olhando quem usa a internet";

    [ObservableProperty]
    public partial string AppsText { get; set; } = string.Empty;

    public ObservableCollection<TrafficRow> Apps { get; } = [];

    private async void RefreshLive()
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;
        try
        {
            await RefreshSpeedAsync();
            if (CanSeeApps)
            {
                RenderApps(await Task.Run(_traffic.Read));
            }

            // O histórico muda devagar: de minuto em minuto basta.
            if (++_ticks % 60 == 0)
            {
                RenderHistory();
            }
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task RefreshSpeedAsync()
    {
        var (adapter, bytes) = await Task.Run(() =>
        {
            // Procurar o adaptador é mais caro que ler o contador dele: só de vez em quando.
            var found = _counted is null || _ticks % 10 == 0 ? _probe.FindAdapter() : _counted;
            return (found, found?.ReadBytes());
        });
        var now = Stopwatch.GetTimestamp();
        if (adapter?.Id == _counted?.Id && _bytes is { } old && bytes is { } fresh && fresh.Down >= old.Down && fresh.Up >= old.Up)
        {
            var seconds = Math.Max(0.2, Stopwatch.GetElapsedTime(_bytesAt, now).TotalSeconds);
            var down = (fresh.Down - old.Down) * 8 / seconds;
            var up = (fresh.Up - old.Up) * 8 / seconds;
            ShowSpeed(down, up);
        }

        (_counted, _bytes, _bytesAt) = (adapter, bytes, now);
    }

    private void ShowSpeed(double down, double up)
    {
        DownText = ConnectionText.Speed(down);
        UpText = ConnectionText.Speed(up);
        _speed = down + up;
        SpeedHistory.Add(down);
        while (SpeedHistory.Count > ChartPoints)
        {
            SpeedHistory.RemoveAt(0);
        }

        // Folga em cima da linha, e nunca uma escala tão pequena que o silêncio pareça montanha.
        ChartMaximum = Math.Max(2_000_000, SpeedHistory.Max() * 1.15);
        RenderFullLine();
    }

    private void OnGlanced(object? sender, ConnectionGlance glance) => Post(() =>
    {
        _pingNow = glance.PingMs;
        RenderFullLine();
    });

    private void RenderFullLine()
    {
        var idle = _monitor.BaselinePing;
        if (LineCongestion.IsFull(idle, _pingNow, _speed))
        {
            _fullPing = _pingNow;
        }
        else if (_speed < 1_500_000)
        {
            _fullPing = null;
        }

        FullLineText = _fullPing is { } full && idle is { } calm
            ? $"Com a internet cheia, o ping sobe de {ConnectionText.Ms(calm)[..^3]} para {ConnectionText.Ms(full)}. Pausar downloads grandes ajuda na hora do jogo."
            : string.Empty;
    }

    // ---------- Apps ----------

    private void RenderApps(IReadOnlyList<AppTraffic> traffic)
    {
        var limited = UpdatesLimited;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var shown = traffic.Where(t => t.DownBitsPerSecond + t.UpBitsPerSecond > 2_000 || _paused.ContainsKey(t.Name)).Take(MaximumApps).ToList();
        var top = Math.Max(1_000_000, shown.Count == 0 ? 0 : shown.Max(s => s.DownBitsPerSecond));
        foreach (var name in _paused.Keys.Where(p => shown.All(s => !s.Name.Equals(p, StringComparison.OrdinalIgnoreCase))))
        {
            shown.Add(new AppTraffic(name, _paused[name], 0, 0));
        }

        var position = 0;
        foreach (var app in shown)
        {
            seen.Add(app.Name);
            var row = Apps.FirstOrDefault(r => r.Key.Equals(app.Name, StringComparison.OrdinalIgnoreCase));
            if (row is null)
            {
                row = NewRow(app);
                Apps.Insert(Math.Min(position, Apps.Count), row);
            }
            else if (Apps.IndexOf(row) is var at && Math.Abs(at - position) > 1)
            {
                // Trocas entre vizinhos não valem o pulo da lista.
                Apps.Move(at, Math.Min(position, Apps.Count - 1));
            }

            row.Paths = app.Paths;
            row.IsHeld = row.IsWindows ? limited : _paused.ContainsKey(app.Name);
            row.Down = ConnectionText.Speed(app.DownBitsPerSecond);
            row.Up = ConnectionText.Speed(app.UpBitsPerSecond);
            row.Fraction = app.DownBitsPerSecond / top;
            row.Detail = Describe(row, app);
            row.ActionText = _changing.Contains(app.Name) ? "Um instante" : (row.IsWindows, row.IsHeld) switch
            {
                (true, false) => "Limitar",
                (true, true) => "Tirar limite",
                (_, true) => "Retomar",
                _ => CanPause(app) ? "Pausar internet" : string.Empty,
            };
            position++;
        }

        for (var i = Apps.Count - 1; i >= 0; i--)
        {
            if (!seen.Contains(Apps[i].Key))
            {
                Apps.RemoveAt(i);
            }
        }

        var total = shown.Sum(s => s.DownBitsPerSecond + s.UpBitsPerSecond);
        var first = shown.Count > 0 ? shown[0] : null;
        AppsTitle = first is null || total < 200_000 ? "Quase nada usando a internet agora"
            : first.DownBitsPerSecond + first.UpBitsPerSecond > total * 0.7 && total > 2_000_000 ? $"{Apps[0].Name} está usando quase toda a internet"
            : shown.Count == 1 ? "1 app usando a internet" : $"{shown.Count} apps usando a internet";
        AppsText = FullLineText.Length > 0 ? FullLineText : "A lista muda sozinha. Conta só o que vai e vem da internet, não da rede de casa.";
    }

    private TrafficRow NewRow(AppTraffic app)
    {
        var windows = app.Name.Equals(WindowsServices, StringComparison.OrdinalIgnoreCase);
        var path = app.Paths.Count > 0 ? app.Paths[0] : null;
        return new TrafficRow(app.Name, windows ? "Atualizações e serviços do Windows" : _icons.GetDisplayName(app.Name, path), windows ? null : _icons.GetIcon(path)) { IsWindows = windows };
    }

    private static string Describe(TrafficRow row, AppTraffic app) => (row.IsWindows, row.IsHeld) switch
    {
        (true, true) => "Atualizações limitadas a 10% da internet",
        (true, _) => "Dá para limitar a velocidade das atualizações",
        (_, true) => "Aberto, mas sem internet até você retomar",
        _ => app.DownBitsPerSecond >= app.UpBitsPerSecond * 2 ? "Baixando agora" : app.UpBitsPerSecond >= app.DownBitsPerSecond * 2 ? "Enviando agora" : "Trocando dados",
    };

    /// <summary>Nunca oferece pausar peças do Windows nem o próprio Clarion.</summary>
    private static bool CanPause(AppTraffic app)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return app.Paths.Count > 0
            && !SystemProcesses.IsProtected(app.Name)
            && app.Paths.All(p => !p.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)
                && (windows.Length == 0 || !p.StartsWith(windows + "\\", StringComparison.OrdinalIgnoreCase)));
    }

    private bool UpdatesLimited => _store.Current.Adjustments.Any(a => a is { Kind: AdjustmentKind.LimitUpdates, CanUndo: true });

    [RelayCommand]
    private async Task ToggleAppAsync(TrafficRow? row)
    {
        if (row is null || !_changing.Add(row.Key))
        {
            return;
        }

        row.ActionText = "Um instante";
        try
        {
            if (row.IsWindows)
            {
                await ToggleUpdatesAsync();
            }
            else if (_paused.TryGetValue(row.Key, out var paths))
            {
                if (await _pause.ResumeAsync(paths))
                {
                    _paused.Remove(row.Key);
                    Show($"{row.Name} voltou a ter internet.");
                }
                else
                {
                    Show($"Não consegui devolver a internet para {row.Name}. Tente de novo.", error: true);
                }
            }
            else if (!await Task.Run(() => _pause.IsAvailable))
            {
                Show("O Firewall do Windows está desligado, e a pausa depende dele.", error: true);
            }
            else if (await _pause.PauseAsync(row.Paths))
            {
                _paused[row.Key] = row.Paths;
                Show($"{row.Name} ficou sem internet até você retomar. O app continua aberto.");
            }
            else
            {
                Show($"O Windows não deixou pausar {row.Name}.", error: true);
            }
        }
        finally
        {
            _changing.Remove(row.Key);
        }

        RenderHeld();
    }

    private async Task ToggleUpdatesAsync()
    {
        if (_store.Current.Adjustments.FirstOrDefault(a => a is { Kind: AdjustmentKind.LimitUpdates, CanUndo: true }) is { } active)
        {
            await UndoRecordsAsync([active]);
            return;
        }

        var limit = _changes.LimitUpdates();
        if (await limit.ReadAsync(CancellationToken.None) is not { } previous)
        {
            Show("Este Windows não deixa limitar as atualizações por aqui.", error: true);
            return;
        }

        var record = new AdjustmentRecord(Guid.NewGuid(), limit.Kind, _time.GetLocalNow(), null, previous, "Até 10% da internet", Pending: true);
        _store.Update(h => h.Save(record));
        if (await limit.ApplyAsync(CancellationToken.None))
        {
            _store.Update(h => h.Save(record with { Pending = false }));
            Show("As atualizações do Windows vão usar até 10% da internet.");
        }
        else
        {
            await _changes.UndoAsync(record, CancellationToken.None);
            _store.Update(h => h.Forget(record.Id));
            Show("O Windows não deixou limitar as atualizações.", error: true);
        }

        RenderHistory();
    }

    /// <summary>Atualiza os botões na hora, sem esperar a próxima leitura.</summary>
    private void RenderHeld()
    {
        foreach (var row in Apps)
        {
            row.IsHeld = row.IsWindows ? UpdatesLimited : _paused.ContainsKey(row.Key);
            row.ActionText = (row.IsWindows, row.IsHeld) switch
            {
                (true, false) => "Limitar",
                (true, true) => "Tirar limite",
                (_, true) => "Retomar",
                _ => row.ActionText.Length == 0 ? "" : "Pausar internet",
            };
        }
    }

    // ---------- Ping estável ----------

    public bool StablePingInGames => _settings.Current.StablePingInGames;

    [RelayCommand]
    private void ToggleStablePing() => SetStablePing(!StablePingInGames);

    private void SetStablePing(bool on)
    {
        _settings.Update(s => s with { StablePingInGames = on });
        OnPropertyChanged(nameof(StablePingInGames));
        RenderStablePing();
    }

    private string StablePingText() => (StablePingInGames, _monitor.Game, _monitor.StablePingOn) switch
    {
        (false, _, _) => "Pausa a busca por outras redes enquanto você joga",
        (_, null, _) => "Liga sozinho quando um jogo abre e desliga quando ele fecha",
        (_, { } game, true) => $"Ligado agora, por causa do jogo aberto ({game})",
        _ => "Tem um jogo aberto, mas o seu Wi-Fi não aceitou esse ajuste",
    };

    private void RenderStablePing()
    {
        if (Improvements.Any(i => i.IsStablePing))
        {
            Improvements = [.. Improvements.Select(i => i.IsStablePing ? i with { Detail = StablePingText() } : i)];
        }
    }

    private async void OnGameChanged(object? sender, GameChange change)
    {
        // O vigia avisa e logo em seguida liga: espera um instante para mostrar o resultado certo.
        await Task.Delay(1000);
        Post(RenderStablePing);
    }

    // ---------- Histórico ----------

    [ObservableProperty]
    public partial string DayTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<HourBar>? Hours { get; set; }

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
        var day = history.LastDay(now);
        DayTitle = ConnectionText.DaySummary(day);
        Hours = [.. day.Select(d => Bar(d.Hour, d.Reading))];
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

    private static HourBar Bar(DateTimeOffset hour, HourReading? reading)
    {
        var label = $"{hour.Hour}h";
        return reading switch
        {
            null => new HourBar(label, 0, HourTone.Off, $"{label}: sem medição (PC desligado ou Clarion fechado)"),
            { Drops: > 0 } => new HourBar(label, reading.AveragePing, HourTone.Down, $"{label}: caiu {(reading.Drops == 1 ? "1 vez" : $"{reading.Drops} vezes")}"),
            { Unstable: true } => new HourBar(label, reading.AveragePing, HourTone.Unstable, $"{label}: oscilou, ping médio de {ConnectionText.Ms(reading.AveragePing)}"),
            _ => new HourBar(label, reading.AveragePing, HourTone.Normal, $"{label}: ping médio de {ConnectionText.Ms(reading.AveragePing)}"),
        };
    }

    [RelayCommand]
    private void CopyReport()
    {
        try
        {
            Clipboard.SetText(ConnectionText.SupportReport(_reading, _testedAt, _signal, _store.Current, _time.GetLocalNow()));
            Show("Copiado. É só colar na conversa com o suporte da operadora.");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Show("Outro programa está usando a área de transferência. Tente de novo.", error: true);
        }
    }

    private static void Post(Action action) => Application.Current?.Dispatcher.BeginInvoke(action);
}
