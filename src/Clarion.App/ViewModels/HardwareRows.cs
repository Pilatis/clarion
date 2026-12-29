using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Clarion.App.Controls;
using Clarion.Core.Hardware;
using Clarion.Core.Specs;

namespace Clarion.App.ViewModels;

public enum HardwareTab
{
    Health,
    Specs,
    History,
}

/// <summary>Um número com nome, no topo da página ou dentro de um cartão.</summary>
public sealed record HardwareFact(string Label, string Value, ProtectionTone Tone = ProtectionTone.Neutral);

/// <summary>O cartão de um disco ou da bateria.</summary>
public sealed record PartCard(string RingText, string RingLabel, double RingValue, string Name, string Where, string Badge, ProtectionTone Tone, IReadOnlyList<HardwareFact> Facts, string Note)
{
    /// <summary>Calor vem de uso: o botão leva ao que está usando o PC.</summary>
    public bool ShowProcesses { get; init; }

    public ProtectionTone RingTone { get; init; } = ProtectionTone.Good;
}

/// <summary>Uma temperatura agora. Sem barra quando a peça não informa.</summary>
public sealed record HeatRow(LineIconKind Icon, string Title, string Detail, string Value, double Percent, ProtectionTone Tone)
{
    public bool HasValue => Percent > 0;

    /// <summary>O texto do botão da linha. Vazio quando não há nada a fazer.</summary>
    public string Action { get; init; } = string.Empty;
}

/// <summary>Uma linha com ícone, texto e selo.</summary>
public sealed record HardwareRow(LineIconKind Icon, string Title, string Detail, string Badge, ProtectionTone Tone, int Index);

/// <summary>Um pente de memória ou um encaixe livre, no desenho da placa-mãe.</summary>
public sealed record MemoryStick(string Label, bool IsFilled, double Width);

/// <summary>Uma peça que aparece no gráfico de temperatura.</summary>
public sealed record HistoryPart(string Key, string Name);

/// <summary>Uma peça da configuração, como a tela mostra.</summary>
public sealed partial class SpecCard(SpecPart part) : ObservableObject
{
    public SpecPart Part { get; } = part;

    public LineIconKind Icon { get; } = part.Kind switch
    {
        SpecKind.Processor => LineIconKind.Chip,
        SpecKind.Memory => LineIconKind.Memory,
        SpecKind.Graphics => LineIconKind.Gpu,
        SpecKind.Disk => LineIconKind.Disk,
        SpecKind.Board => LineIconKind.Board,
        SpecKind.Windows => LineIconKind.Windows,
        SpecKind.Monitors => LineIconKind.Monitor,
        SpecKind.Network => LineIconKind.Wifi,
        SpecKind.Sound => LineIconKind.Sound,
        SpecKind.Battery => LineIconKind.Battery,
        _ => LineIconKind.Shield,
    };

    public ProtectionTone Tone { get; } = HardwareTones.Of(part.State);

    /// <summary>O título da peça na placa e nos cartões pequenos.</summary>
    public string Title { get; } = NameIsTitle(part.Kind) ? part.Name : part.Category;

    /// <summary>A linha de baixo: o que o título ainda não disse.</summary>
    public string Line { get; } = NameIsTitle(part.Kind) || part.Summary.Length > 0 ? string.Join(", ", new[] { part.Summary, part.Now }.Where(t => !string.IsNullOrEmpty(t))) : part.Name;

    private static bool NameIsTitle(SpecKind kind) => kind is SpecKind.Processor or SpecKind.Graphics or SpecKind.Disk or SpecKind.Windows or SpecKind.Monitors;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

internal static class HardwareTones
{
    public static ProtectionTone Of(PartState state) => state switch
    {
        PartState.Good => ProtectionTone.Good,
        PartState.Attention => ProtectionTone.Warning,
        PartState.Critical => ProtectionTone.Danger,
        _ => ProtectionTone.Neutral,
    };
}

/// <summary>
/// Um lugar numa lista que muda ao vivo. O cartão fica e só o conteúdo troca, então as animações de
/// entrada não se repetem a cada leitura e os anéis deslizam do valor antigo para o novo.
/// </summary>
public sealed partial class LiveSlot<T>(T data, int index) : ObservableObject
{
    public int Index { get; } = index;

    [ObservableProperty]
    public partial T Data { get; set; } = data;
}

internal static class LiveSlots
{
    /// <summary>Troca o conteúdo lugar a lugar, e só cria ou tira os que sobram.</summary>
    public static void Sync<T>(this ObservableCollection<LiveSlot<T>> slots, IReadOnlyList<T> items)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (i < slots.Count)
            {
                slots[i].Data = items[i];
            }
            else
            {
                slots.Add(new LiveSlot<T>(items[i], i));
            }
        }

        while (slots.Count > items.Count)
        {
            slots.RemoveAt(slots.Count - 1);
        }
    }
}
