using Clarion.Core.Hardware;
using Clarion.Core.Specs;

namespace Clarion.App.Services.Hardware;

/// <summary>
/// Acompanha a saúde das peças enquanto o Clarion está aberto, mesmo na bandeja: guarda o histórico
/// e avisa antes de um disco dar problema. Com a página fechada são poucas leituras curtas a cada
/// cinco minutos.
/// </summary>
public sealed class HardwareMonitor(IHardwareProbe probe, HardwareStore store, SettingsService settings, TimeProvider time) : IDisposable
{
    /// <summary>Deixa o PC terminar de ligar antes da primeira leitura.</summary>
    private static readonly TimeSpan s_warmUp = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan s_calm = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan s_watched = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_relist = TimeSpan.FromHours(1);
    private static readonly TimeSpan s_stale = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan s_flush = TimeSpan.FromMinutes(30);

    /// <summary>Um disco morrendo pode travar a resposta. Os outros não esperam por ele.</summary>
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(8);

    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _round = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly Dictionary<string, Task<DiskStatus>> _reads = [];
    private readonly HashSet<string> _told = [];
    private readonly Lock _specsGate = new();
    private IReadOnlyList<DiskIdentity> _disks = [];
    private SystemSignals _signals = SystemSignals.Unavailable;
    private DateTimeOffset _listed;
    private DateTimeOffset _recorded;
    private DateTimeOffset _flushed;
    private Task<PcSpecs>? _specs;
    private volatile bool _watchedNow;
    private bool _started;

    /// <summary>Uma nova leitura das peças. Vem de fora da tela.</summary>
    public event EventHandler<HardwareSnapshot>? Updated;

    /// <summary>Um disco precisa da pessoa.</summary>
    public event EventHandler<HardwareAlert>? AlertRaised;

    /// <summary>Uma leitura deu errado de um jeito que ela não prevê: vai para o registro de erros.</summary>
    public event EventHandler<Exception>? Failed;

    /// <summary>A última leitura; <see cref="HardwareSnapshot.HasData"/> falso até a primeira terminar.</summary>
    public HardwareSnapshot Current { get; private set; } = HardwareSnapshot.Empty;

    public HardwareHistory History => store.Current;

    /// <summary>A página está aberta: lê mais vezes para os números andarem.</summary>
    public bool IsWatched
    {
        get => _watchedNow;
        set
        {
            if (_watchedNow == value)
            {
                return;
            }

            _watchedNow = value;
            if (value && _wake.CurrentCount == 0)
            {
                _wake.Release();
            }
        }
    }

    public void Start()
    {
        if (!_started)
        {
            _started = true;
            _ = Task.Run(RunAsync);
        }
    }

    /// <summary>Lê tudo de novo agora: discos, placa de vídeo, bateria e o registro do Windows.</summary>
    public Task RefreshAsync() => Task.Run(() => RoundAsync(full: true));

    /// <summary>A configuração do PC. Fica guardada; só lê de novo quando pedem.</summary>
    public Task<PcSpecs> GetSpecsAsync(bool again = false)
    {
        lock (_specsGate)
        {
            if (_specs is null || _specs.IsFaulted || (again && _specs.IsCompleted))
            {
                _specs = Task.Run(probe.ReadSpecs);
            }

            return _specs;
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        if (_started)
        {
            store.Flush();
        }

        _stop.Dispose();
    }

    private async Task RunAsync()
    {
        var token = _stop.Token;
        try
        {
            await _wake.WaitAsync(s_warmUp, token).ConfigureAwait(false);
            while (true)
            {
                var age = time.GetLocalNow() - _listed;
                try
                {
                    await RoundAsync(full: age > (IsWatched && Current.When < time.GetLocalNow() - s_watched * 3 ? s_stale : s_relist)).ConfigureAwait(false);
                }
                catch (Exception error) when (error is not (OperationCanceledException or ObjectDisposedException))
                {
                    // Uma rodada com defeito não pode deixar os discos sem vigia: a próxima tenta de novo.
                    Failed?.Invoke(this, error);
                }

                await _wake.WaitAsync(IsWatched ? s_watched : s_calm, token).ConfigureAwait(false);
            }
        }
        catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException)
        {
            // O Clarion está fechando.
        }
    }

    private async Task RoundAsync(bool full)
    {
        await _round.WaitAsync(_stop.Token).ConfigureAwait(false);
        try
        {
            var now = time.GetLocalNow();
            if (full || _disks.Count == 0)
            {
                _disks = probe.ListDisks() ?? _disks;
                _signals = probe.ReadSignals().OnlyFrom(_disks);
                _listed = now;
            }

            var disks = await Task.WhenAll(_disks.Select(ReadDiskAsync)).ConfigureAwait(false);
            var battery = full || Current.Battery is not null ? Isolated(probe.ReadBattery, null) : null;
            var gpus = Isolated(probe.ReadGpus, []);
            var processor = Isolated(probe.ReadProcessor, new ProcessorStatus(ProcessorHeatState.Silent));
            var when = time.GetLocalNow();
            var snapshot = new HardwareSnapshot(when, disks, gpus, battery, _signals) { Processor = processor.After(Current, when) };
            Current = snapshot;
            Remember(snapshot, full);
            Updated?.Invoke(this, snapshot);
        }
        finally
        {
            _round.Release();
        }
    }

    /// <summary>
    /// Sensores e placas de vídeo passam por bibliotecas que tropeçam em alguns modelos. A peça com
    /// defeito fica sem número, e os discos lidos na mesma rodada continuam vigiados.
    /// </summary>
    private T Isolated<T>(Func<T> read, T silent)
    {
        try
        {
            return read();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (_told.Add($"{read.Method.Name}: {error.GetType()}"))
            {
                Failed?.Invoke(this, error); // uma vez só: a mesma falha se repete a cada rodada
            }

            return silent;
        }
    }

    private async Task<DiskStatus> ReadDiskAsync(DiskIdentity disk)
    {
        var last = History.Find(disk.Key)?.LastReading;
        Task<DiskStatus> read;
        lock (_reads)
        {
            // Uma leitura travada continua sendo a mesma: pedir outra só empilharia mais uma.
            if (!_reads.TryGetValue(disk.Key, out read!) || read.IsCompleted)
            {
                _reads[disk.Key] = read = Task.Run(() => probe.ReadDisk(disk, last));
            }
        }

        try
        {
            return await read.WaitAsync(s_patience, _stop.Token).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return DiskStatus.From(disk, last);
        }
    }

    /// <summary>Com a página aberta as leituras são muitas; no histórico entra uma a cada cinco minutos.</summary>
    private void Remember(HardwareSnapshot snapshot, bool full)
    {
        if (!full && snapshot.When - _recorded < s_calm - s_watched)
        {
            return;
        }

        _recorded = snapshot.When;
        IReadOnlyList<HardwareAlert> alerts = [];
        store.Update(
            history =>
            {
                history = history.Add(snapshot);
                if (settings.Current.NotifyHardware)
                {
                    (alerts, var told) = HardwareWatch.Check(history.Told, snapshot);
                    history = history with { Told = told };
                }

                return history;
            },
            write: false);

        if (alerts.Count > 0 || snapshot.When - _flushed > s_flush)
        {
            _flushed = snapshot.When;
            store.Flush();
        }

        foreach (var alert in alerts)
        {
            AlertRaised?.Invoke(this, alert);
        }
    }
}
