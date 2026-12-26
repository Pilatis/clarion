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
    private readonly SettingsService _settings;
    private readonly TimeProvider _time;
    private readonly ProtectionWatch _watch = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(20) };
    private readonly DispatcherTimer _resume = new();
    private bool _refreshing;

    public ProtectionService(IAntivirusSource source, IStartupPrograms startup, SettingsService settings, TimeProvider time)
    {
        _source = source;
        _startup = startup;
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
            Reading = await Task.Run(_source.Read);
        }
        finally
        {
            _refreshing = false;
        }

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
