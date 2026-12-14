using Clarion.Core.Memory;

namespace Clarion.Core.Settings;

/// <summary>Preferências do usuário, salvas em JSON.</summary>
public sealed record AppSettings
{
    public bool AutoCleanEnabled { get; init; }

    public int ThresholdPercent { get; init; } = 80;

    public int CooldownMinutes { get; init; } = 5;

    public bool ScheduleEnabled { get; init; }

    public int ScheduleIntervalMinutes { get; init; } = 60;

    public MemoryCleanTargets MemoryTargets { get; init; } = MemoryCleanTargets.WorkingSets | MemoryCleanTargets.StandbyList;

    public IReadOnlyList<string> ExcludedProcesses { get; init; } = [];

    public bool NotifyOnClean { get; init; } = true;

    /// <summary>Avisos do Windows quando a memória fica alta ou o disco quase cheio.</summary>
    public bool AlertsEnabled { get; init; } = true;

    public bool MinimizeToTray { get; init; } = true;

    public bool StartWithWindows { get; init; }

    /// <summary>Se o tour de boas-vindas da Clari já foi visto (ou pulado).</summary>
    public bool TourSeen { get; init; }

    public ThemePreference Theme { get; init; } = ThemePreference.Dark;

    /// <summary>Categorias marcadas pelo usuário na última vez. Vazio usa o padrão de cada categoria.</summary>
    public IReadOnlyList<string> SelectedCategories { get; init; } = [];

    public AutoCleanPolicy ToPolicy() => new()
    {
        ThresholdEnabled = AutoCleanEnabled,
        ThresholdPercent = Math.Clamp(ThresholdPercent, 30, 98),
        Cooldown = TimeSpan.FromMinutes(Math.Max(1, CooldownMinutes)),
        ScheduleEnabled = ScheduleEnabled,
        ScheduleInterval = TimeSpan.FromMinutes(Math.Max(5, ScheduleIntervalMinutes)),
    };
}

/// <summary>Tema da interface.</summary>
public enum ThemePreference
{
    System,
    Light,
    Dark,
}
