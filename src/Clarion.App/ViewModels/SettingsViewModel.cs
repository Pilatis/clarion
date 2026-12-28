using System.Diagnostics;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.Schedule;
using Clarion.Core.Settings;

namespace Clarion.App.ViewModels;

/// <summary>Períodos oferecidos para a análise automática.</summary>
public enum ScanTimeOfDay
{
    Morning = 9,
    Afternoon = 14,
    Night = 20,
}

public sealed partial class SettingsViewModel : ObservableObject
{
    /// <summary>Pedido para abrir o tour de boas-vindas (botão "Ver o tour de novo").</summary>
    public event EventHandler? TourRequested;

    [RelayCommand]
    private void ShowTour() => TourRequested?.Invoke(this, EventArgs.Empty);

    public const string RepositoryUrl = "https://github.com/Pilatis/clarion";

    private readonly SettingsService _settings;
    private readonly ThemeService _theme;
    private readonly StartupService _startup;
    private readonly bool _loading;

    public SettingsViewModel(SettingsService settings, ThemeService theme, StartupService startup, ProtectionViewModel protection, UpdateViewModel updates)
    {
        Protection = protection;
        Updates = updates;
        _settings = settings;
        _theme = theme;
        _startup = startup;

        _loading = true;
        var current = settings.Current;
        Theme = current.Theme;
        StartWithWindows = current.StartWithWindows;
        OpenWithoutPrompt = current.OpenWithoutPrompt;
        MinimizeToTray = current.MinimizeToTray;
        TrayShowsMemory = current.TrayShowsMemory;
        NotifyOnClean = current.NotifyOnClean;
        AlertsEnabled = current.AlertsEnabled;
        ScanScheduleEnabled = current.ScanScheduleEnabled;
        ScanFrequency = current.ScanFrequency;
        ScanDay = current.ScanDay;
        ScanTime = current.ScanHour switch { < 12 => ScanTimeOfDay.Morning, < 18 => ScanTimeOfDay.Afternoon, _ => ScanTimeOfDay.Night };
        _loading = false;
    }

    /// <summary>Para copiar o diagnóstico da proteção.</summary>
    public ProtectionViewModel Protection { get; }

    /// <summary>Versões novas do Clarion.</summary>
    public UpdateViewModel Updates { get; }

    public string Version { get; } =
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.1.0";

    [ObservableProperty]
    public partial ThemePreference Theme { get; set; }

    [ObservableProperty]
    public partial bool StartWithWindows { get; set; }

    /// <summary>Abrir como administrador sem o Windows perguntar toda vez.</summary>
    [ObservableProperty]
    public partial bool OpenWithoutPrompt { get; set; }

    /// <summary>Explica o estado da abertura como administrador.</summary>
    public string AdminText => !StartupService.IsProtectedInstall
        ? "O Clarion abre como administrador. Para o Windows parar de perguntar, reinstale com o instalador novo (ele usa Arquivos de Programas)."
        : OpenWithoutPrompt
            ? "O Clarion abre como administrador e o Windows não pergunta de novo. Os sites e pastas que ele abre continuam sem administrador."
            : "O Clarion abre como administrador, e o Windows pergunta a cada abertura.";

    public bool CanChangeAdminPrompt => _startup.CanSkipPrompt;

    [ObservableProperty]
    public partial bool MinimizeToTray { get; set; }

    [ObservableProperty]
    public partial bool TrayShowsMemory { get; set; }

    [ObservableProperty]
    public partial bool NotifyOnClean { get; set; }

    [ObservableProperty]
    public partial bool AlertsEnabled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NextScanText))]
    public partial bool ScanScheduleEnabled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NextScanText), nameof(IsWeekly))]
    public partial ScanFrequency ScanFrequency { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NextScanText))]
    public partial DayOfWeek ScanDay { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NextScanText))]
    public partial ScanTimeOfDay ScanTime { get; set; }

    public bool IsWeekly => ScanFrequency == ScanFrequency.Weekly;

    public string NextScanText => ScanScheduleEnabled
        ? $"Próxima análise: {new ScanSchedule(ScanFrequency, ScanDay, (int)ScanTime).Describe(DateTime.Now)}. O Clarion precisa estar aberto ou na bandeja; se o PC estiver desligado, eu analiso assim que ele ligar."
        : "Desligada. Você ainda pode analisar quando quiser pela página Limpeza.";

    partial void OnScanScheduleEnabledChanged(bool value) => SaveSchedule();

    partial void OnScanFrequencyChanged(ScanFrequency value) => SaveSchedule();

    partial void OnScanDayChanged(DayOfWeek value) => SaveSchedule();

    partial void OnScanTimeChanged(ScanTimeOfDay value) => SaveSchedule();

    private void SaveSchedule()
    {
        if (_loading)
        {
            return;
        }

        // Mudar o horário recomeça a contagem: a próxima análise é no novo horário, não agora.
        _settings.Update(s => s with
        {
            ScanScheduleEnabled = ScanScheduleEnabled,
            ScanFrequency = ScanFrequency,
            ScanDay = ScanDay,
            ScanHour = (int)ScanTime,
            LastScheduledScan = DateTime.Now,
        });
    }

    /// <summary>Troca entre o tema escuro e o claro (atalho da busca rápida).</summary>
    public void ToggleTheme() => Theme = Theme == ThemePreference.Light ? ThemePreference.Dark : ThemePreference.Light;

    [RelayCommand]
    private static void OpenRepository() => ShellLauncher.Open(RepositoryUrl);

    partial void OnThemeChanged(ThemePreference value)
    {
        if (_loading)
        {
            return;
        }

        _theme.Apply(value);
        _settings.Update(s => s with { Theme = value });
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (_loading)
        {
            return;
        }

        _startup.SetEnabled(value);
        _settings.Update(s => s with { StartWithWindows = value });
    }

    partial void OnOpenWithoutPromptChanged(bool value)
    {
        OnPropertyChanged(nameof(AdminText));
        if (_loading)
        {
            return;
        }

        _startup.SetOpenWithoutPrompt(value);
        _settings.Update(s => s with { OpenWithoutPrompt = value });
    }

    partial void OnTrayShowsMemoryChanged(bool value)
    {
        if (!_loading)
        {
            _settings.Update(s => s with { TrayShowsMemory = value });
        }
    }

    partial void OnMinimizeToTrayChanged(bool value)
    {
        if (!_loading)
        {
            _settings.Update(s => s with { MinimizeToTray = value });
        }
    }

    partial void OnNotifyOnCleanChanged(bool value)
    {
        if (!_loading)
        {
            _settings.Update(s => s with { NotifyOnClean = value });
        }
    }

    partial void OnAlertsEnabledChanged(bool value)
    {
        if (!_loading)
        {
            _settings.Update(s => s with { AlertsEnabled = value });
        }
    }
}
