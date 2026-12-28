using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Clarion.Core.Hardware;

public enum DiskKind
{
    Unknown,
    Hdd,
    Ssd,
}

public enum DiskBus
{
    Unknown,
    Sata,
    Nvme,
    Usb,
    Other,
}

/// <summary>Como está uma peça. A ordem é da menos para a mais grave.</summary>
public enum PartState
{
    Unknown,
    Good,
    Attention,
    Critical,
}

/// <summary>O que o próprio Windows acha do disco.</summary>
public enum WindowsDiskHealth
{
    Unknown,
    Healthy,
    Warning,
    Unhealthy,
}

/// <summary>Os avisos que um SSD NVMe dá por conta própria (byte "Critical Warning" do registro de saúde).</summary>
[Flags]
public enum NvmeWarnings
{
    None = 0,
    SpareLow = 1,
    Temperature = 2,
    ReliabilityDegraded = 4,
    ReadOnly = 8,
    BackupFailed = 16,
}

/// <summary>De onde vieram os números do disco.</summary>
public enum DiskSource
{
    None,
    NvmeLog,
    AtaStatistics,
    Smart,
    Windows,
}

/// <summary>Um disco físico do PC.</summary>
/// <remarks><see cref="Number"/>: Número que o Windows dá ao disco (o N de PhysicalDriveN). Pode mudar ao reiniciar.</remarks>
public sealed record DiskIdentity(
    int Number,
    string Name,
    DiskKind Kind,
    DiskBus Bus,
    ulong SizeBytes,
    IReadOnlyList<string> Letters,
    WindowsDiskHealth Windows = WindowsDiskHealth.Unknown,
    string? Serial = null,
    string? Firmware = null)
{
    /// <summary>Identifica o mesmo disco entre uma abertura e outra, sem guardar o número de série.</summary>
    [JsonIgnore]
    public string Key { get; } = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Name}|{Serial}|{SizeBytes}")))[..16];

    [JsonIgnore]
    public bool IsExternal => Bus == DiskBus.Usb;
}

/// <summary>
/// Uma leitura do disco. Nulo quer dizer que o disco não informou: nunca vira zero, porque
/// "0 erros" e "não sei" são respostas diferentes.
/// </summary>
public sealed record DiskReading
{
    public DiskSource Source { get; init; }

    public int? TemperatureC { get; init; }

    /// <summary>A partir de quanto o próprio disco se considera quente.</summary>
    public int? HotAtC { get; init; }

    /// <summary>Desgaste do SSD, de 0 a 100 ou mais: o fabricante conta 100 como o fim do previsto.</summary>
    public int? UsedPercent { get; init; }

    public long? PowerOnHours { get; init; }

    public long? PowerCycles { get; init; }

    public long? UnsafeShutdowns { get; init; }

    public ulong? WrittenBytes { get; init; }

    /// <summary>Dados que o disco não conseguiu ler ou gravar.</summary>
    public long? MediaErrors { get; init; }

    /// <summary>Setores com defeito que o disco trocou por reservas (só faz sentido em HD).</summary>
    public long? ReallocatedSectors { get; init; }

    /// <summary>Setores que falharam e esperam nova tentativa (só em HD).</summary>
    public long? PendingSectors { get; init; }

    /// <summary>O disco avisa que está prestes a falhar.</summary>
    public bool PredictsFailure { get; init; }

    public NvmeWarnings Warnings { get; init; }

    /// <summary>O que resta da vida prevista. Passou do previsto, fica em 0.</summary>
    [JsonIgnore]
    public int? LifePercent => UsedPercent is { } used ? Math.Clamp(100 - used, 0, 100) : null;

    /// <summary>Trouxe algum número que dá para mostrar.</summary>
    [JsonIgnore]
    public bool HasData => TemperatureC is not null || UsedPercent is not null || PowerOnHours is not null
        || MediaErrors is not null || ReallocatedSectors is not null;

    /// <summary>Completa o que falta aqui com outra leitura do mesmo disco. O que já existe não muda.</summary>
    public DiskReading Or(DiskReading? other) => other is null ? this : this with
    {
        Source = Source == DiskSource.None ? other.Source : Source,
        TemperatureC = TemperatureC ?? other.TemperatureC,
        HotAtC = HotAtC ?? other.HotAtC,
        UsedPercent = UsedPercent ?? other.UsedPercent,
        PowerOnHours = PowerOnHours ?? other.PowerOnHours,
        PowerCycles = PowerCycles ?? other.PowerCycles,
        UnsafeShutdowns = UnsafeShutdowns ?? other.UnsafeShutdowns,
        WrittenBytes = WrittenBytes ?? other.WrittenBytes,
        MediaErrors = MediaErrors ?? other.MediaErrors,
        ReallocatedSectors = ReallocatedSectors ?? other.ReallocatedSectors,
        PendingSectors = PendingSectors ?? other.PendingSectors,
        PredictsFailure = PredictsFailure || other.PredictsFailure,
        Warnings = Warnings | other.Warnings,
    };
}
