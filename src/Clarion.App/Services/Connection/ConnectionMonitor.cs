using Clarion.Core.Network;

namespace Clarion.App.Services.Connection;

/// <summary>Um jogo começou ou terminou.</summary>
/// <param name="Name">Programa do jogo; nulo quando terminou.</param>
public sealed record GameChange(string? Name);

/// <summary>
/// Acompanha a conexão enquanto o Clarion está aberto, mesmo na bandeja: guarda as medições de cada
/// hora, reconhece quedas e liga o Ping estável quando um jogo abre.
/// </summary>
public sealed class ConnectionMonitor(IConnectionProbe probe, IStablePing stable, ConnectionStore store, SettingsService settings, TimeProvider time) : IDisposable
{
    private static readonly TimeSpan s_calm = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_watched = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_suspicious = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_flush = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan s_reinforce = TimeSpan.FromSeconds(30);

    private readonly CancellationTokenSource _stop = new();
    private readonly ConnectionWatch _watch = new();
    private readonly ConnectionRecorder _recorder = new();
    private DateTimeOffset _flushed;
    private DateTimeOffset _reinforced;
    private bool _wasDown;
    private int _gameId;
    private int _held;
    private bool _started;

    /// <summary>Uma nova olhada na conexão. Vem de fora da tela.</summary>
    public event EventHandler<ConnectionGlance>? Glanced;

    /// <summary>A internet acabou de cair.</summary>
    public event EventHandler<DropCause>? WentDown;

    /// <summary>A internet voltou.</summary>
    public event EventHandler<ConnectionDrop>? CameBack;

    public event EventHandler<GameChange>? GameChanged;

    /// <summary>Uma olhada deu errado de um jeito que as leituras não preveem: vai para o registro de erros.</summary>
    public event EventHandler<Exception>? Failed;

    /// <summary>A página está aberta: olha mais vezes para os números andarem.</summary>
    public bool IsWatched { get; set; }

    /// <summary>O jogo aberto agora, se houver.</summary>
    public string? Game { get; private set; }

    public bool StablePingOn => stable.IsOn;

    /// <summary>O ping normal desta conexão.</summary>
    public double? BaselinePing => _watch.BaselinePing;

    public bool IsDown => _watch.IsDown;

    public void Start()
    {
        if (!_started)
        {
            _started = true;
            _flushed = time.GetLocalNow();
            _ = Task.Run(RunAsync);
        }
    }

    /// <summary>
    /// Para de contar quedas enquanto o próprio Clarion mexe na rede. Descarte para voltar.
    /// </summary>
    public IDisposable Hold()
    {
        Interlocked.Increment(ref _held);
        return new Release(this);
    }

    public void Dispose()
    {
        _stop.Cancel();
        stable.Dispose();
        if (_started)
        {
            if (_watch.IsDown)
            {
                // Fechou no meio de uma queda: o que já passou dela fica registrado.
                store.Update(h => h.AddDrop(new ConnectionDrop(_watch.DownSince, time.GetLocalNow() - _watch.DownSince, _watch.Cause)), write: false);
            }

            store.Flush();
        }

        _stop.Dispose();
    }

    private async Task RunAsync()
    {
        var token = _stop.Token;
        try
        {
            while (true)
            {
                try
                {
                    await LookAsync(token).ConfigureAwait(false);
                }
                catch (Exception error) when (error is not (OperationCanceledException or ObjectDisposedException))
                {
                    // Uma olhada com defeito não pode deixar a conexão sem vigia: a próxima tenta de novo.
                    Failed?.Invoke(this, error);
                }

                await Task.Delay(_watch.IsSuspicious ? s_suspicious : IsWatched ? s_watched : s_calm, time, token).ConfigureAwait(false);
            }
        }
        catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException)
        {
            // O Clarion está fechando.
        }
    }

    private async Task LookAsync(CancellationToken token)
    {
        if (Volatile.Read(ref _held) == 0)
        {
            var glance = await probe.GlanceAsync(token).ConfigureAwait(false);
            if (Volatile.Read(ref _held) == 0)
            {
                Process(glance);
            }
        }

        WatchGame();
    }

    private void Process(ConnectionGlance glance)
    {
        var drop = _watch.Add(glance);
        var sample = _recorder.Add(glance, glance.PingMs is { } ping && _watch.IsSpike(ping), _watch.IsDown);
        store.Update(h => h.Add(sample), write: false);

        if (_watch.IsDown && !_wasDown)
        {
            WentDown?.Invoke(this, _watch.Cause);
        }

        _wasDown = _watch.IsDown;
        if (drop is not null)
        {
            store.Update(h => h.AddDrop(drop));
            CameBack?.Invoke(this, drop);
        }
        else if (glance.When - _flushed > s_flush)
        {
            _flushed = glance.When;
            store.Flush();
        }

        Glanced?.Invoke(this, glance);
    }

    /// <summary>Um jogo na frente conta como aberto até fechar, mesmo que a pessoa alterne de janela.</summary>
    private void WatchGame()
    {
        if (Game is not null && ProcessPath.Find(_gameId) is not { Length: > 0 })
        {
            Game = null;
            GameChanged?.Invoke(this, new GameChange(null));
        }

        if (Game is null && ProcessPath.Foreground() is { } id && ProcessPath.Find(id) is { } path && GameDetector.IsGame(path))
        {
            _gameId = id;
            Game = Path.GetFileNameWithoutExtension(path);
            GameChanged?.Invoke(this, new GameChange(Game));
        }

        var wanted = settings.Current.StablePingInGames && Game is not null;
        if (!wanted)
        {
            if (stable.IsOn)
            {
                stable.TurnOff();
            }

            return;
        }

        // O Windows desliga sozinho quando o Wi-Fi reconecta: reforça de tempos em tempos.
        var now = time.GetLocalNow();
        if (!stable.IsOn || now - _reinforced > s_reinforce)
        {
            _reinforced = now;
            stable.TurnOn(probe.FindAdapter());
        }
    }

    private sealed class Release(ConnectionMonitor owner) : IDisposable
    {
        private ConnectionMonitor? _owner = owner;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _owner, null) is { } monitor)
            {
                monitor._watch.Reset();
                monitor._wasDown = false;
                Interlocked.Decrement(ref monitor._held);
            }
        }
    }
}
