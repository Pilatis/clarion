using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Controls;
using Clarion.App.Services.Connection;
using Clarion.Core.Formatting;
using Clarion.Core.Network;
using Clarion.Core.Processes;

namespace Clarion.App.ViewModels;

/// <summary>O que muda sozinho com a página aberta: uso da internet, apps e Ping estável.</summary>
public sealed partial class ConnectionViewModel
{
    private const string WindowsServices = "svchost";
    private const int ChartPoints = 60;
    private const int MaximumApps = 30;

    private readonly DispatcherTimer _live = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<string, IReadOnlyList<string>> _paused = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _changing = new(StringComparer.OrdinalIgnoreCase);
    private AdapterInfo? _counted;
    private AdapterBytes? _bytes;
    private AdapterBytes? _appsFrom;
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

        // O contador do adaptador primeiro: assim ele nunca marca menos que a soma dos apps.
        (_appsFrom, CanSeeApps) = await Task.Run(() => (_probe.FindAdapter()?.ReadBytes(), _traffic.StartListening()));
    }

    public void Deactivate()
    {
        _monitor.IsWatched = false;
        _live.Stop();
        _bytes = null;
        _appsFrom = null;
        SpeedHistory.Clear();
        _ = Task.Run(_traffic.StopListening);
    }

    // ---------- Usando a internet agora ----------

    [ObservableProperty]
    public partial bool CanSeeApps { get; set; } = true;

    [ObservableProperty]
    public partial string DownText { get; set; } = "–";

    [ObservableProperty]
    public partial string UpText { get; set; } = "–";

    /// <summary>A maior velocidade do gráfico, que não tem escala desenhada.</summary>
    [ObservableProperty]
    public partial string PeakText { get; set; } = string.Empty;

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

    [ObservableProperty]
    public partial string AppsDownText { get; set; } = "–";

    [ObservableProperty]
    public partial string AppsUpText { get; set; } = "–";

    /// <summary>A soma dos apps ao lado do contador do adaptador: dá para conferir que nada ficou de fora.</summary>
    [ObservableProperty]
    public partial string AppsCheckText { get; set; } = string.Empty;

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
                var reading = await Task.Run(_traffic.Read);
                if (_live.IsEnabled)
                {
                    RenderApps(reading);
                }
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
        if (!_live.IsEnabled)
        {
            return;
        }

        if (bytes?.Since(_bytes) is { } traffic)
        {
            ShowSpeed(traffic.DownBitsPerSecond, traffic.UpBitsPerSecond);
        }

        (_counted, _bytes) = (adapter, bytes);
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

        var peak = SpeedHistory.Max();
        PeakText = $"Maior velocidade baixando no último minuto: {ConnectionText.Speed(peak)}";

        // Folga em cima da linha, e nunca uma escala tão pequena que o silêncio pareça montanha.
        ChartMaximum = Math.Max(1_000_000, peak * 1.15);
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

    private void RenderApps(TrafficReading reading)
    {
        var limited = UpdatesLimited;
        var traffic = reading.Apps;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var shown = traffic.Where((t, i) => i < MaximumApps || _paused.ContainsKey(t.Name)).ToList();
        foreach (var name in _paused.Keys.Where(p => shown.All(s => !s.Name.Equals(p, StringComparison.OrdinalIgnoreCase))))
        {
            shown.Add(new AppTraffic(name, _paused[name], 0, 0, 0, 0));
        }

        // A barra compara os apps entre si; com quase nada passando, ninguém parece encher a internet.
        var top = Math.Max(1_000_000, shown.Count == 0 ? 0 : shown.Max(s => s.DownBitsPerSecond));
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
            row.Total = $"{ByteSize.Format(app.DownBytes)} / {ByteSize.Format(app.UpBytes)}";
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

        RenderAppsTotal(reading);
    }

    private void RenderAppsTotal(TrafficReading reading)
    {
        var traffic = reading.Apps;
        var (down, up) = (traffic.Sum(t => t.DownBitsPerSecond), traffic.Sum(t => t.UpBitsPerSecond));
        AppsDownText = ConnectionText.Speed(down);
        AppsUpText = ConnectionText.Speed(up);

        var active = traffic.Where(t => t.DownBitsPerSecond + t.UpBitsPerSecond > 0).ToList();
        var first = active.MaxBy(t => t.DownBitsPerSecond + t.UpBitsPerSecond);
        AppsTitle = first is null ? "Nenhum app trocando dados agora"
            : first.DownBitsPerSecond + first.UpBitsPerSecond > (down + up) * 0.7 && down + up > 2_000_000
                && Apps.FirstOrDefault(r => r.Key.Equals(first.Name, StringComparison.OrdinalIgnoreCase)) is { } row ? $"{row.Name} está usando quase toda a internet"
            : active.Count == 1 ? "1 app usando a internet agora" : $"{active.Count} apps usando a internet agora";
        AppsText = FullLineText.Length > 0 ? FullLineText : "Conta só o que vai e vem da internet, não da rede de casa. Velocidade média dos últimos 3 segundos.";

        _appsFrom ??= _bytes;
        if (_bytes?.Since(_appsFrom) is not { } total)
        {
            // Trocou de rede no meio: recomeça a comparação.
            (_appsFrom, AppsCheckText) = (_bytes, string.Empty);
            return;
        }

        var (appsDown, appsUp) = (traffic.Sum(t => t.DownBytes), traffic.Sum(t => t.UpBytes));
        AppsCheckText = $"Desde que você abriu a página, há {ConnectionText.HowLong(total.Elapsed)}: os apps baixaram {ByteSize.Format(appsDown)} e enviaram {ByteSize.Format(appsUp)}. "
            + $"O contador do Windows marca {ByteSize.Format(total.DownBytes)} e {ByteSize.Format(total.UpBytes)}, porque inclui a rede de casa e os dados de controle, e porque o uso por app chega 1 ou 2 segundos depois."
            + (_counted is { HasVpn: true } ? " Com a VPN ligada, o mesmo dado aparece duas vezes: no app e na VPN." : string.Empty)
            + (reading.IsComplete ? string.Empty : " O Windows deixou de avisar parte do tráfego, então a lista por app pode estar abaixo do real.");
    }

    private TrafficRow NewRow(AppTraffic app)
    {
        var windows = app.Name.Equals(WindowsServices, StringComparison.OrdinalIgnoreCase);
        var path = app.Paths.Count > 0 ? app.Paths[0] : null;
        var name = app.Name switch
        {
            TrafficMeter.Closed => "Programas que já fecharam",
            "System" => "Sistema do Windows",
            _ => windows ? "Atualizações e serviços do Windows" : null,
        };
        return new TrafficRow(app.Name, name ?? _icons.GetDisplayName(app.Name, path), name is null ? _icons.GetIcon(path) : null) { IsWindows = windows };
    }

    private static string Describe(TrafficRow row, AppTraffic app) => (row.IsWindows, row.IsHeld) switch
    {
        (true, true) => "Atualizações limitadas a 10% da internet",
        (true, _) => "Dá para limitar a velocidade das atualizações",
        (_, true) => "Aberto, mas sem internet até você retomar",
        _ when app.Name == TrafficMeter.Closed => "Usaram a internet e fecharam em seguida",
        _ when app.DownBitsPerSecond + app.UpBitsPerSecond <= 0 => "Parado agora",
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

    // ---------- Suporte ----------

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
