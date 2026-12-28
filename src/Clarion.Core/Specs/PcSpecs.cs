namespace Clarion.Core.Specs;

/// <summary>O processador, como o Windows informa.</summary>
public sealed record ProcessorSpec(string Name)
{
    public string? Maker { get; init; }

    public int? Cores { get; init; }

    public int? Threads { get; init; }

    public int? BaseMegahertz { get; init; }

    public long? L2Kilobytes { get; init; }

    public long? L3Kilobytes { get; init; }

    public string? Socket { get; init; }

    public bool? Virtualization { get; init; }
}

/// <summary>Um pente de memória encaixado.</summary>
public sealed record MemoryModuleSpec(string Slot, ulong Bytes)
{
    /// <summary>Tipo no código da tabela SMBIOS (24 é DDR3, 26 é DDR4, 34 é DDR5).</summary>
    public int? TypeCode { get; init; }

    /// <summary>Velocidade em uso, em milhões de transferências por segundo.</summary>
    public int? Speed { get; init; }

    /// <summary>Velocidade que o pente suporta.</summary>
    public int? RatedSpeed { get; init; }

    public string? Maker { get; init; }

    public string? PartNumber { get; init; }

    public string? Serial { get; init; }
}

public sealed record MemorySpec(IReadOnlyList<MemoryModuleSpec> Modules)
{
    public ulong? UsableBytes { get; init; }

    /// <summary>Quantos encaixes a placa-mãe diz ter.</summary>
    public int? Slots { get; init; }

    public ulong InstalledBytes => Modules.Aggregate(0UL, (sum, m) => sum + m.Bytes);
}

/// <summary>A placa-mãe, o BIOS e, em máquina de marca, o modelo do computador.</summary>
public sealed record BoardSpec
{
    public string? Maker { get; init; }

    public string? Product { get; init; }

    public string? Serial { get; init; }

    public string? ComputerMaker { get; init; }

    public string? ComputerModel { get; init; }

    public string? ComputerSerial { get; init; }

    public string? BiosMaker { get; init; }

    public string? BiosVersion { get; init; }

    public DateTime? BiosDate { get; init; }
}

public sealed record GraphicsSpec(string Name)
{
    public ulong? MemoryBytes { get; init; }

    public string? DriverVersion { get; init; }

    public DateTime? DriverDate { get; init; }

    /// <summary>Código de erro do Gerenciador de Dispositivos; 0 é funcionando.</summary>
    public int ProblemCode { get; init; }
}

public sealed record MonitorSpec(string Name)
{
    public int? Width { get; init; }

    public int? Height { get; init; }

    public int? Hertz { get; init; }

    public double? Inches { get; init; }

    public int? Year { get; init; }

    public string? Serial { get; init; }
}

public sealed record NetworkSpec(string Name, bool IsWifi)
{
    public bool IsConnected { get; init; }

    public long? BitsPerSecond { get; init; }

    public string? Mac { get; init; }

    public IReadOnlyList<string> Addresses { get; init; } = [];

    public int ProblemCode { get; init; }
}

public sealed record SoundSpec(string Name, int ProblemCode = 0);

/// <summary>O Windows e a segurança que vem da placa-mãe.</summary>
public sealed record WindowsSpec
{
    public string? Edition { get; init; }

    /// <summary>Ex.: "25H2".</summary>
    public string? Release { get; init; }

    public string? Build { get; init; }

    public string? Architecture { get; init; }

    public DateTime? InstalledOn { get; init; }

    public string? ComputerName { get; init; }

    public string? UserName { get; init; }

    public bool? Uefi { get; init; }

    public bool? SecureBoot { get; init; }

    /// <summary>Versão do TPM; vazio quando o PC não tem.</summary>
    public string? Tpm { get; init; }
}

/// <summary>A configuração do PC. O que o Windows não informou fica nulo, nunca inventado.</summary>
public sealed record PcSpecs
{
    public ProcessorSpec? Processor { get; init; }

    public MemorySpec? Memory { get; init; }

    public BoardSpec? Board { get; init; }

    public IReadOnlyList<GraphicsSpec> Graphics { get; init; } = [];

    public IReadOnlyList<MonitorSpec> Monitors { get; init; } = [];

    public IReadOnlyList<NetworkSpec> Networks { get; init; } = [];

    public IReadOnlyList<SoundSpec> Sounds { get; init; } = [];

    public WindowsSpec? Windows { get; init; }
}
