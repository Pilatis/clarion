using Clarion.Core.Hardware;

namespace Clarion.Core.Slowness;

/// <summary>Um programa e quanto ele pesou durante a medição.</summary>
/// <param name="Name">Nome do processo, sem ".exe".</param>
/// <param name="DisplayName">Nome que a pessoa conhece.</param>
/// <param name="CpuPercent">Média do processador durante a medição.</param>
/// <param name="MemoryBytes">Memória em uso no fim da medição.</param>
/// <param name="CanEnd">Falso para o que é do Windows e para o próprio Clarion.</param>
/// <param name="IsLowPriority">Já cede a vez para os outros programas.</param>
/// <param name="Path">Onde fica o programa, para mostrar o ícone.</param>
public sealed record ProgramLoad(string Name, string DisplayName, double CpuPercent, long MemoryBytes, bool CanEnd = true, bool IsLowPriority = false, string? Path = null);

/// <summary>Quem mais leu e gravou no disco, e a parte dele no total (0 a 1).</summary>
public sealed record DiskUser(ProgramLoad Program, double Share);

/// <summary>Economia de energia ligada no Windows.</summary>
public enum PowerLimit
{
    None,
    SaverPlan,
    BatterySaver,
}

/// <param name="UsedPercent">Uso médio durante a medição.</param>
/// <param name="SpeedPercent">Velocidade em relação à de fábrica (passa de 100 com o turbo). Nulo se o Windows não informou.</param>
/// <param name="Power">Economia de energia ligada.</param>
public sealed record ProcessorReading(double UsedPercent, double? SpeedPercent = null, PowerLimit Power = PowerLimit.None);

/// <param name="UsedPercent">Parte da memória em uso.</param>
/// <param name="UsedBytes">Memória em uso.</param>
/// <param name="TotalBytes">Memória do PC.</param>
/// <param name="PagesPerSecond">Quantas vezes por segundo o Windows buscou no disco algo que não cabia na memória.</param>
public sealed record MemoryReading(double UsedPercent, long UsedBytes, long TotalBytes, double? PagesPerSecond = null);

/// <param name="Name">Letra do disco do Windows, como "C:".</param>
/// <param name="FreeBytes">Espaço livre.</param>
/// <param name="TotalBytes">Tamanho.</param>
/// <param name="ActivePercent">Parte do tempo em que o disco esteve ocupado.</param>
/// <param name="ResponseMs">Quanto cada leitura ou gravação demorou, em média.</param>
/// <param name="TopUser">Quem mais usou o disco.</param>
/// <param name="Hardware">O tipo, a temperatura e a saúde da peça, lidos pela Saúde do PC.</param>
public sealed record DriveReading(string Name, long FreeBytes, long TotalBytes, double? ActivePercent = null, double? ResponseMs = null, DiskUser? TopUser = null,
    DiskStatus? Hardware = null)
{
    public double FreeFraction => TotalBytes <= 0 ? 1 : (double)FreeBytes / TotalBytes;
}

/// <param name="Enabled">Programas ligados para abrir com o Windows.</param>
/// <param name="Open">Quantos deles deu para reconhecer entre os abertos agora.</param>
/// <param name="MemoryBytes">Memória que eles usam agora.</param>
/// <param name="BootTime">Quanto o Windows levou para ligar, medido por ele mesmo.</param>
public sealed record StartupReading(int Enabled, int Open, long MemoryBytes, TimeSpan? BootTime = null);

/// <param name="IsDown">Sem internet agora.</param>
/// <param name="PingMs">Ping médio recente.</param>
/// <param name="Unstable">Parte sensível das respostas veio lenta ou se perdeu nas medições recentes.</param>
public sealed record InternetReading(bool IsDown, double? PingMs = null, bool Unstable = false);

/// <summary>Tudo que foi medido para responder "por que meu PC está lento?". Nulo é o que não deu para medir.</summary>
public sealed record SlownessReading
{
    public ProcessorReading? Processor { get; init; }

    public MemoryReading? Memory { get; init; }

    public DriveReading? Disk { get; init; }

    public StartupReading? Startup { get; init; }

    public InternetReading? Internet { get; init; }

    /// <summary>Os programas abertos, em qualquer ordem.</summary>
    public IReadOnlyList<ProgramLoad> Programs { get; init; } = [];

    /// <summary>Processo do jogo aberto, se houver.</summary>
    public string? Game { get; init; }
}
