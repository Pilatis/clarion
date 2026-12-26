using System.Windows.Threading;
using Clarion.Core.Security;
using Clarion.Core.Startup;

namespace Clarion.App.Services;

/// <summary>
/// Mantém a situação da proteção em dia e faz a vigia leve: antivírus desligado ou desatualizado,
/// ameaça pendente e programa novo abrindo com o Windows. Com a proteção pausada, não avisa nada.
/// </summary>
public sealed class ProtectionService
{
    private static readonly TimeSpan s_interval = TimeSpan.FromMinutes(5);

    private readonly IAntivirusSource _source;
    private readonly IStartupPrograms _startup;
    private readonly IRiskScanner _risks;
    private readonly SettingsService _settings;
    private readonly TimeProvider _time;
    private readonly ProtectionWatch _watch = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(20) };
    private readonly DispatcherTimer _resume = new();
    private bool _refreshing;

    public ProtectionService(IAntivirusSource source, IStartupPrograms startup, IRiskScanner risks, SettingsService settings, TimeProvider time)
    {
        _source = source;
        _startup = startup;
        _risks = risks;
        _settings = settings;
        _time = time;
        _timer.Tick += async (_, _) =>
        {
            _timer.Interval = s_interval;
            await RefreshAsync();
            await WatchAsync();
        };
        _resume.Tick += (_, _) =>
        {
            _resume.Stop();
            EndExpiredPause();
        };
    }

    /// <summary>A situação mudou (ou foi lida de novo).</summary>
    public event EventHandler? Changed;

    public event EventHandler<ProtectionAlert>? AlertRaised;

    /// <summary>Nulo até a primeira leitura.</summary>
    public AntivirusReading? Reading { get; private set; }

    /// <summary>O que o Defender já achou; nulo se não deu para ler.</summary>
    public IReadOnlyList<ThreatDetection>? Detections { get; private set; }

    /// <summary>O que o Clarion quer perguntar; nulo até a primeira olhada.</summary>
    public ReviewResult? Review { get; private set; }

    public IReadOnlyList<string> Trusted => _settings.Current.TrustedItems;

    public IReadOnlyList<ProtectionEvent> History => _settings.Current.ProtectionHistory;

    public ProtectionPause Pause => _settings.Current.Protection;

    public bool IsPaused => Pause.IsActive(_time.GetLocalNow(), BootTime);

    public ProtectionState State => ProtectionStatus.Evaluate(Reading, Pause, _time.GetLocalNow(), BootTime);

    /// <summary>A situação do antivírus do Windows, mesmo com o Clarion pausado.</summary>
    public ProtectionState AntivirusState => ProtectionStatus.OfAntivirus(Reading, _time.GetLocalNow());

    private DateTimeOffset BootTime => _time.GetLocalNow() - TimeSpan.FromMilliseconds(Environment.TickCount64);

    public void Start()
    {
        EndExpiredPause();
        _timer.Start();
    }

    public void TurnOn() => SetPause(ProtectionPause.On);

    public void TurnOff(PauseMode mode) => SetPause(ProtectionPause.Start(mode, _time.GetLocalNow(), BootTime));

    public async Task RefreshAsync()
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;
        try
        {
            (Reading, Detections) = await Task.Run(() => (_source.Read(), _source.ReadDetections()));
        }
        finally
        {
            _refreshing = false;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Procura o que vale perguntar. Demora mais que a leitura do antivírus, então roda à parte.</summary>
    public async Task ReviewAsync()
    {
        var trusted = Trusted;
        Review = await Task.Run(() => _risks.Scan(trusted));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Trust(ReviewEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _settings.Update(s => s with { TrustedItems = [.. s.TrustedItems.Where(k => k != entry.TrustKey), entry.TrustKey] });
        Forget(entry);
    }

    public void Untrust(string key) => _settings.Update(s => s with { TrustedItems = [.. s.TrustedItems.Where(k => k != key)] });

    /// <summary>Tira o item da lista porque ele já foi resolvido.</summary>
    public void Forget(ReviewEntry entry)
    {
        if (Review is { } review)
        {
            Review = review with { Items = [.. review.Items.Where(e => e != entry)] };
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Log(string title, string detail, bool isProblem = false)
    {
        _settings.Update(s => s with { ProtectionHistory = ProtectionLog.Add(s.ProtectionHistory, new(_time.GetLocalNow(), title, detail, isProblem)) });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void SetPause(ProtectionPause pause)
    {
        _settings.Update(s => s with { Protection = pause });
        ScheduleResume();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Volta a ligar quando a pausa acaba, na hora certa e não só na próxima checagem.</summary>
    private void EndExpiredPause()
    {
        if (Pause.Mode != PauseMode.None && !IsPaused)
        {
            SetPause(ProtectionPause.On);
            return;
        }

        ScheduleResume();
    }

    private void ScheduleResume()
    {
        _resume.Stop();
        if (Pause.Until is { } until)
        {
            var wait = until - _time.GetLocalNow();
            _resume.Interval = wait > TimeSpan.FromSeconds(1) ? wait : TimeSpan.FromSeconds(1);
            _resume.Start();
        }
    }

    private async Task WatchAsync()
    {
        EndExpiredPause();
        if (IsPaused)
        {
            return;
        }

        if (_watch.OnState(State, Reading?.Threats is [var first, ..] ? first.FileName : null) is { } alert)
        {
            AlertRaised?.Invoke(this, alert);
        }

        var entries = await Task.Run(_startup.List);
        var previous = _settings.Current.KnownStartup;
        var (known, added) = ProtectionWatch.CompareStartup(previous, entries);
        if (!ReferenceEquals(known, previous))
        {
            _settings.Update(s => s with { KnownStartup = known });
        }

        if (ProtectionWatch.StartupAlert(added) is { } startupAlert)
        {
            AlertRaised?.Invoke(this, startupAlert);
        }
    }
}
