using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.Formatting;
using Clarion.Core.Memory;
using Clarion.Core.Processes;
using Clarion.Core.Settings;
using Clarion.Core.History;

namespace Clarion.App.ViewModels;

public sealed partial class MemoryViewModel : ObservableObject
{
    private readonly MemoryMonitor _monitor;
    private readonly MemoryCleaner _cleaner;
    private readonly AutoCleanService _autoClean;
    private readonly SettingsService _settings;
    private readonly ElevationService _elevation;
    private readonly IProcessSource _processes;
    private readonly AppIconService _icons;
    private bool _loading;

    private readonly CleanupHistory _history;

    public MemoryViewModel(
        MemoryMonitor monitor,
        MemoryCleaner cleaner,
        AutoCleanService autoClean,
        SettingsService settings,
        ElevationService elevation,
        IProcessSource processes,
        AppIconService icons,
        CleanupHistory history)
    {
        _history = history;
        _monitor = monitor;
        _cleaner = cleaner;
        _autoClean = autoClean;
        _settings = settings;
        _elevation = elevation;
        _processes = processes;
        _icons = icons;
        ProgramsView = CollectionViewSource.GetDefaultView(Programs);
        ProgramsView.Filter = MatchesSearch;

        LoadSettings(settings.Current);
        _monitor.SampleTaken += (_, snapshot) => Application.Current?.Dispatcher.BeginInvoke(() => OnSample(snapshot));
        _autoClean.Cleaned += (_, result) => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            ShowResult(result);
            AutoCleaned?.Invoke(this, result);
        });
    }

    /// <summary>Disparado depois de uma limpeza automática (a bandeja mostra o aviso).</summary>
    public event EventHandler<MemoryCleanResult>? AutoCleaned;

    public ObservableCollection<double> History { get; } = [];

    public int HistoryCapacity => _monitor.HistorySize;

    public bool IsAdministrator => _elevation.IsAdministrator;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PercentText))]
    public partial double UsedPercent { get; set; }

    [ObservableProperty]
    public partial MemoryLevel Level { get; set; }

    [ObservableProperty]
    public partial string UsedText { get; set; } = "-";

    [ObservableProperty]
    public partial string AvailableText { get; set; } = "-";

    [ObservableProperty]
    public partial string TotalText { get; set; } = "-";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CleanNowCommand))]
    public partial bool IsCleaning { get; set; }

    [ObservableProperty]
    public partial string? LastResultTitle { get; set; }

    [ObservableProperty]
    public partial string? LastResultDetail { get; set; }

    [RelayCommand]
    private void DismissLastResult() => LastResultTitle = null;

    // Preferências

    [ObservableProperty]
    public partial bool AutoCleanEnabled { get; set; }

    [ObservableProperty]
    public partial double ThresholdPercent { get; set; }

    [ObservableProperty]
    public partial double CooldownMinutes { get; set; }

    [ObservableProperty]
    public partial bool ScheduleEnabled { get; set; }

    [ObservableProperty]
    public partial double ScheduleIntervalMinutes { get; set; }

    [ObservableProperty]
    public partial bool CleanWorkingSets { get; set; }

    [ObservableProperty]
    public partial bool CleanStandbyList { get; set; }

    [ObservableProperty]
    public partial bool CleanSystemCache { get; set; }

    /// <summary>Programas que a limpeza de memória nunca toca (nomes sem ".exe").</summary>
    public ObservableCollection<string> ExcludedNames { get; } = [];

    /// <summary>Programas abertos agora, para marcar quais ignorar.</summary>
    public ObservableCollection<ProgramChoice> Programs { get; } = [];

    public ICollectionView ProgramsView { get; }

    [ObservableProperty]
    public partial string ProgramSearch { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLoadingPrograms { get; set; }

    public bool HasExcluded => ExcludedNames.Count > 0;

    /// <summary>Disparado quando a lista de ignorados muda (a tela de análise acompanha).</summary>
    public event EventHandler? ExcludedChanged;

    public bool IsExcluded(string name) => ExcludedNames.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>Marca ou desmarca um programa como ignorado e salva na hora.</summary>
    public void SetExcluded(string name, bool excluded)
    {
        var current = ExcludedNames.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        if (excluded && current is null)
        {
            ExcludedNames.Add(name);
        }
        else if (!excluded && current is not null)
        {
            ExcludedNames.Remove(current);
        }
        else
        {
            return;
        }

        foreach (var program in Programs.Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            program.SetExcludedSilently(excluded);
        }

        OnPropertyChanged(nameof(HasExcluded));
        SaveSettings();
        ExcludedChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void RemoveExcluded(string name) => SetExcluded(name, false);

    [RelayCommand]
    private async Task RefreshProgramsAsync()
    {
        if (IsLoadingPrograms)
        {
            return;
        }

        IsLoadingPrograms = true;
        try
        {
            var apps = await Task.Run(() =>
            {
                var usage = new ProcessUsageTracker(_processes, TimeProvider.System).Sample();
                // Só programas com executável conhecido: processos protegidos do Windows ficam de fora.
                return usage.Where(u => u.Path is not null)
                    .Select(u => (u.Name, u.Path, u.WorkingSetBytes, Display: _icons.GetDisplayName(u.Name, u.Path), Icon: _icons.GetIcon(u.Path)))
                    .ToList();
            });

            Programs.Clear();
            foreach (var app in apps)
            {
                Programs.Add(new ProgramChoice(app.Name, app.Display, app.Icon, ByteSize.Format(app.WorkingSetBytes), IsExcluded(app.Name), SetExcluded));
            }

            // Ignorados que não estão abertos agora também aparecem, para poder desmarcar.
            foreach (var name in ExcludedNames.Where(n => !Programs.Any(p => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase))).ToList())
            {
                Programs.Add(new ProgramChoice(name, name, null, "fechado", isExcluded: true, SetExcluded));
            }
        }
        finally
        {
            IsLoadingPrograms = false;
        }
    }

    partial void OnProgramSearchChanged(string value) => ProgramsView.Refresh();

    private bool MatchesSearch(object item) =>
        string.IsNullOrWhiteSpace(ProgramSearch)
        || (item is ProgramChoice p
            && (p.Name.Contains(ProgramSearch.Trim(), StringComparison.OrdinalIgnoreCase)
                || p.DisplayName.Contains(ProgramSearch.Trim(), StringComparison.OrdinalIgnoreCase)));

    public string PercentText => $"{UsedPercent:0}%";

    public double ChartThreshold => AutoCleanEnabled ? ThresholdPercent : double.NaN;

    private bool CanCleanNow() => !IsCleaning;

    [RelayCommand(CanExecute = nameof(CanCleanNow))]
    private async Task CleanNowAsync()
    {
        IsCleaning = true;
        PopupPercent = UsedPercent;
        PopupTitle = "Liberando memória";
        PopupText = "A Clari está tirando dos programas a memória que eles não estão usando.";
        IsPopupWorking = true;
        IsPopupOpen = true;
        try
        {
            // A animação dura pelo menos uns 3 s, mesmo que a limpeza seja instantânea.
            var clean = _cleaner.CleanAsync(CurrentTargets(), _autoClean.ExcludedProcesses, AutoCleanReason.Manual);
            await Task.WhenAll(clean, Task.Delay(3000));
            var result = await clean;
            if (result is not null)
            {
                ShowResult(result);
                _monitor.Sample();
                PopupPercent = result.After.UsedPercent;
                PopupTitle = result.FreedBytes > 0 ? $"{ByteSize.Format(result.FreedBytes)} liberados" : "A memória já estava leve";
                PopupText = $"{result.Details.ProcessesTrimmed} programas otimizados  ·  uso foi de {result.Before.UsedPercent:0}% para {result.After.UsedPercent:0}%";
            }
            else
            {
                PopupTitle = "Não deu para limpar agora";
                PopupText = "Tente de novo em alguns segundos.";
            }

            IsPopupWorking = false;
            await Task.Delay(2200);
        }
        finally
        {
            IsPopupOpen = false;
            IsPopupWorking = false;
            IsCleaning = false;
        }
    }

    /// <summary>O pop-up animado da limpeza de memória está na tela.</summary>
    [ObservableProperty]
    public partial bool IsPopupOpen { get; set; }

    /// <summary>Verdadeiro enquanto limpa; falso mostra o resultado (a Clari comemora).</summary>
    [ObservableProperty]
    public partial bool IsPopupWorking { get; set; }

    [ObservableProperty]
    public partial double PopupPercent { get; set; }

    [ObservableProperty]
    public partial string PopupTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PopupText { get; set; } = string.Empty;

    [RelayCommand]
    private void RestartAsAdministrator() => _elevation.RestartAsAdministrator("memoria");

    private void OnSample(MemorySnapshot snapshot)
    {
        UsedPercent = snapshot.UsedPercent;
        Level = snapshot.UsedPercent >= 85 ? MemoryLevel.High : snapshot.UsedPercent >= 70 ? MemoryLevel.Elevated : MemoryLevel.Normal;
        UsedText = ByteSize.Format(snapshot.UsedBytes);
        AvailableText = ByteSize.Format(snapshot.AvailableBytes);
        TotalText = ByteSize.Format(snapshot.TotalBytes);

        History.Add(snapshot.UsedPercent);
        while (History.Count > _monitor.HistorySize)
        {
            History.RemoveAt(0);
        }
    }

    private void ShowResult(MemoryCleanResult result)
    {
        var origin = result.Reason switch
        {
            AutoCleanReason.Threshold => "Limpeza automática (limite atingido)",
            AutoCleanReason.Schedule => "Limpeza agendada",
            _ => "Limpeza manual",
        };

        var title = result.FreedBytes > 0
            ? $"{ByteSize.Format(result.FreedBytes)} liberados"
            : "A memória já estava otimizada";
        LastResultTitle = null;
        LastResultDetail = $"{origin} às {result.After.Timestamp.ToLocalTime():HH:mm}  ·  {result.Details.ProcessesTrimmed} programas otimizados";
        LastResultTitle = title;
        if (result.FreedBytes > 0)
        {
            _history.Add(new HistoryEntry(result.After.Timestamp, HistoryKind.Memoria, (long)result.FreedBytes, result.Details.ProcessesTrimmed, origin));
        }
    }

    private MemoryCleanTargets CurrentTargets()
    {
        var targets = MemoryCleanTargets.None;
        if (CleanWorkingSets)
        {
            targets |= MemoryCleanTargets.WorkingSets;
        }

        if (CleanStandbyList)
        {
            targets |= MemoryCleanTargets.StandbyList;
        }

        if (CleanSystemCache)
        {
            targets |= MemoryCleanTargets.SystemFileCache;
        }

        return targets;
    }

    private void LoadSettings(AppSettings settings)
    {
        _loading = true;
        AutoCleanEnabled = settings.AutoCleanEnabled;
        ThresholdPercent = settings.ThresholdPercent;
        CooldownMinutes = settings.CooldownMinutes;
        ScheduleEnabled = settings.ScheduleEnabled;
        ScheduleIntervalMinutes = settings.ScheduleIntervalMinutes;
        CleanWorkingSets = settings.MemoryTargets.HasFlag(MemoryCleanTargets.WorkingSets);
        CleanStandbyList = settings.MemoryTargets.HasFlag(MemoryCleanTargets.StandbyList);
        CleanSystemCache = settings.MemoryTargets.HasFlag(MemoryCleanTargets.SystemFileCache);
        ExcludedNames.Clear();
        foreach (var name in settings.ExcludedProcesses)
        {
            ExcludedNames.Add(name);
        }

        _loading = false;
        ApplyToService(settings);
    }

    private void ApplyToService(AppSettings settings)
    {
        _autoClean.Policy = settings.ToPolicy();
        _autoClean.Targets = settings.MemoryTargets;
        _autoClean.ExcludedProcesses = settings.ExcludedProcesses;
    }

    private void SaveSettings()
    {
        if (_loading)
        {
            return;
        }

        var excluded = ExcludedNames.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        _settings.Update(s => s with
        {
            AutoCleanEnabled = AutoCleanEnabled,
            ThresholdPercent = (int)Math.Round(ThresholdPercent),
            CooldownMinutes = (int)Math.Round(CooldownMinutes),
            ScheduleEnabled = ScheduleEnabled,
            ScheduleIntervalMinutes = (int)Math.Round(ScheduleIntervalMinutes),
            MemoryTargets = CurrentTargets(),
            ExcludedProcesses = excluded,
        });
        ApplyToService(_settings.Current);
        OnPropertyChanged(nameof(ChartThreshold));
    }

    partial void OnAutoCleanEnabledChanged(bool value) => SaveSettings();

    partial void OnThresholdPercentChanged(double value) => SaveSettings();

    partial void OnCooldownMinutesChanged(double value) => SaveSettings();

    partial void OnScheduleEnabledChanged(bool value)
    {
        if (value)
        {
            _autoClean.ResetSchedule();
        }

        SaveSettings();
    }

    partial void OnScheduleIntervalMinutesChanged(double value) => SaveSettings();

    partial void OnCleanWorkingSetsChanged(bool value) => SaveSettings();

    partial void OnCleanStandbyListChanged(bool value) => SaveSettings();

    partial void OnCleanSystemCacheChanged(bool value) => SaveSettings();
}
