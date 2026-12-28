using Clarion.Core.Memory;
using Clarion.Core.Schedule;
using Clarion.Core.Security;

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

    public bool StartWithWindows { get; init; } = true;

    /// <summary>
    /// Já ligou o início com o Windows e a bandeja para quem instalou antes de eles virem ligados
    /// por padrão. Roda uma vez só: depois vale o que a pessoa escolher.
    /// </summary>
    public bool AlwaysOnDefaultsApplied { get; init; }

    /// <summary>Ícone da bandeja com a porcentagem de memória no lugar da logo.</summary>
    public bool TrayShowsMemory { get; init; }

    /// <summary>
    /// Abrir como administrador sem o Windows perguntar toda vez (tarefa do Agendador). Só tem
    /// efeito com o Clarion instalado em Arquivos de Programas.
    /// </summary>
    public bool OpenWithoutPrompt { get; init; } = true;

    /// <summary>Procurar versões novas no GitHub uma vez por dia (só avisa; instalar depende da pessoa).</summary>
    public bool CheckForUpdates { get; init; } = true;

    /// <summary>Última vez que procurou versão nova.</summary>
    public DateTime? LastUpdateCheck { get; init; }

    /// <summary>Versão nova que já foi avisada pela bandeja (para não repetir o aviso).</summary>
    public string? NotifiedUpdate { get; init; }

    /// <summary>Se o tour de boas-vindas da Clari já foi visto (ou pulado).</summary>
    public bool TourSeen { get; init; }

    /// <summary>Análise automática do lixo. Só analisa e avisa; limpar sempre depende da pessoa.</summary>
    public bool ScanScheduleEnabled { get; init; } = true;

    public ScanFrequency ScanFrequency { get; init; } = ScanFrequency.Weekly;

    public DayOfWeek ScanDay { get; init; } = DayOfWeek.Monday;

    public int ScanHour { get; init; } = 10;

    /// <summary>Última análise automática, em horário local. Null até o primeiro uso.</summary>
    public DateTime? LastScheduledScan { get; init; }

    /// <summary>Só avisa se achar pelo menos isso (em MB), para não incomodar por pouca coisa.</summary>
    public int ScanNotifyMinMegabytes { get; init; } = 200;

    public ScanSchedule ToScanSchedule() => new(ScanFrequency, ScanDay, ScanHour);

    /// <summary>O botão de ligar e desligar da proteção do Clarion.</summary>
    public ProtectionPause Protection { get; init; } = ProtectionPause.On;

    /// <summary>O que já abria com o Windows, para avisar só do que é novo. Null até a primeira checagem.</summary>
    public IReadOnlyList<string>? KnownStartup { get; init; }

    /// <summary>O que a pessoa disse que é dela, para não perguntar de novo.</summary>
    public IReadOnlyList<string> TrustedItems { get; init; } = [];

    /// <summary>Histórico da proteção, do mais novo para o mais velho.</summary>
    public IReadOnlyList<ProtectionEvent> ProtectionHistory { get; init; } = [];

    /// <summary>Avisar pela bandeja quando a internet cai.</summary>
    public bool NotifyDrops { get; init; } = true;

    /// <summary>Avisar pela bandeja quando um disco dá sinal de problema.</summary>
    public bool NotifyHardware { get; init; } = true;

    /// <summary>Ligar o Ping estável sozinho quando um jogo abre.</summary>
    public bool StablePingInGames { get; init; } = true;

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
