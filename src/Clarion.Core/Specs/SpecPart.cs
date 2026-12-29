using Clarion.Core.Hardware;

namespace Clarion.Core.Specs;

public enum SpecKind
{
    Processor,
    Memory,
    Graphics,
    Disk,
    Board,
    Windows,
    Monitors,
    Network,
    Sound,
    Security,
    Battery,
}

/// <summary>O que uma linha revela sobre a pessoa. Tudo que não é <see cref="Open"/> fica fora da ficha por padrão.</summary>
public enum SpecPrivacy
{
    Open,

    /// <summary>Número de série.</summary>
    Serial,

    /// <summary>Nome do PC ou da pessoa.</summary>
    Identity,

    /// <summary>Endereço na rede.</summary>
    Network,
}

/// <summary>Uma linha da configuração. Valor nulo aparece como "Não informado".</summary>
/// <remarks><see cref="IsHealth"/>: Fala do estado da peça (temperatura, desgaste), não do que ela é.</remarks>
public sealed record SpecRow(string Label, string? Value, SpecPrivacy Privacy = SpecPrivacy.Open, bool IsHealth = false)
{
    public string Text => Value ?? HardwareText.Unknown;

    public bool IsKnown => Value is not null;
}

/// <summary>Uma peça na configuração, com o que se sabe dela e como ela está.</summary>
/// <remarks>
/// <para><see cref="Id"/>: Identifica a peça enquanto a página está aberta ("disk:0").</para>
/// <para><see cref="Name"/>: Nome completo: "AMD Ryzen 5 3600".</para>
/// <para><see cref="Summary"/>: Uma linha curta: "6 núcleos, 12 threads".</para>
/// </remarks>
public sealed record SpecPart(
    SpecKind Kind, string Id, string Category, string Name, string Summary, PartState State, string StateTitle, string StateDetail, IReadOnlyList<SpecRow> Rows)
{
    /// <summary>A temperatura agora, para mostrar ao lado do resumo na tela. Na ficha ela só sai junto com a saúde.</summary>
    public string? Now { get; init; }
}
