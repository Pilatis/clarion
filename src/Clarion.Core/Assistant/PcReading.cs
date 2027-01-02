using Clarion.Core.Hardware;
using Clarion.Core.Programs;
using Clarion.Core.Specs;
using Clarion.Core.Startup;

namespace Clarion.Core.Assistant;

/// <summary>Um programa aberto, com o nome que a pessoa conhece.</summary>
public sealed record OpenApp(string Name, long MemoryBytes, double CpuPercent);

/// <summary>O que as outras telas do Clarion já sabem dizer em uma frase.</summary>
/// <param name="Protection">Situação do antivírus, como aparece na página Proteção.</param>
/// <param name="Connection">Resultado do último teste de conexão. Nulo sem teste.</param>
public sealed record PageFindings(string? Protection = null, string? Connection = null);

/// <summary>
/// A ficha do PC que a Clari consulta: junta num lugar só o que cada tela lê. O que não foi lido fica
/// nulo, e ela diz que não conseguiu ler.
/// </summary>
public sealed record PcReading
{
    public static readonly PcReading Empty = new();

    public PcSpecs? Specs { get; init; }

    public HardwareSnapshot Hardware { get; init; } = HardwareSnapshot.Empty;

    public IReadOnlyList<OpenApp> OpenApps { get; init; } = [];

    public IReadOnlyList<StartupEntry>? Startup { get; init; }

    public IReadOnlyList<InstalledProgram>? Programs { get; init; }

    public PageFindings Pages { get; init; } = new();
}
