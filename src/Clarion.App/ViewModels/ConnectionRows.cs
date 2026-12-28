using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Clarion.App.Controls;
using Clarion.Core.Network;

namespace Clarion.App.ViewModels;

public enum ConnectionTab
{
    Now,
    Apps,
    History,
}

/// <summary>Período do histórico.</summary>
public enum HistoryRange
{
    Day,
    Week,
    Month,
}

/// <summary>O que a altura das barras do histórico mostra.</summary>
public enum HistoryMetric
{
    Ping,
    Loss,
    Data,
}

/// <summary>Um número do histórico, com o que ajuda a entender embaixo.</summary>
public sealed record HistoryTile(string Name, string Value, string Detail, ProtectionTone Tone = ProtectionTone.Neutral);

/// <summary>O que a página está fazendo.</summary>
public enum ConnectionWork
{
    None,
    Testing,
    Optimizing,
    Repairing,
}

/// <summary>Janela aberta por cima da página.</summary>
public enum ConnectionDialog
{
    None,
    Optimize,
    Dns,
    Repair,
    Result,
}

/// <summary>O botão principal do topo.</summary>
public enum ConnectionAction
{
    Test,
    Optimize,
    Repair,
    Support,
}

/// <summary>Uma etapa do teste, da otimização ou do reparo.</summary>
public sealed partial class ConnectionStep(LineIconKind icon, string title, string detail, int index) : ObservableObject
{
    public LineIconKind Icon { get; } = icon;

    public string Title { get; } = title;

    public int Index { get; } = index;

    [ObservableProperty]
    public partial string Detail { get; set; } = detail;

    [ObservableProperty]
    public partial string Badge { get; set; } = "Na fila";

    [ObservableProperty]
    public partial ProtectionTone Tone { get; set; } = ProtectionTone.Neutral;

    public void Begin(string? detail = null) => Set("Agora", ProtectionTone.Busy, detail);

    public void Finish(string? detail = null) => Set("Pronto", ProtectionTone.Good, detail);

    public void Set(string badge, ProtectionTone tone, string? detail)
    {
        Badge = badge;
        Tone = tone;
        Detail = detail ?? Detail;
    }
}

/// <summary>Uma linha de "O que dá para melhorar".</summary>
public sealed record ImproveRow(
    LineIconKind Icon, string Title, string Detail, string Badge, ProtectionTone Tone, int Index, bool IsStablePing = false, bool CanCompare = false)
{
    public bool HasBadge => Badge.Length > 0;
}

/// <summary>Uma opção da janela "Otimizar agora?".</summary>
public sealed partial class OptimizeChoice(AdjustmentKind? kind, LineIconKind icon, string title, string detail) : ObservableObject
{
    /// <summary>Nulo é o Ping estável, que é uma preferência e não uma mudança no Windows.</summary>
    public AdjustmentKind? Kind { get; } = kind;

    public LineIconKind Icon { get; } = icon;

    public string Title { get; } = title;

    public string Detail { get; } = detail;

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;
}

/// <summary>Uma comparação de antes e depois.</summary>
public sealed record CompareRow(string Name, string Before, string After, double BeforeFraction, double AfterFraction, bool Better);

/// <summary>Um serviço de DNS na comparação.</summary>
public sealed record DnsRow(string Name, string Detail, string Time, double Fraction, string Badge, ProtectionTone Tone, bool IsBest)
{
    public bool HasBadge => Badge.Length > 0;
}

/// <summary>Uma queda no histórico.</summary>
public sealed record DropRow(LineIconKind Icon, string Title, string Detail, string Badge, ProtectionTone Tone, int Index);

/// <summary>Um ajuste no histórico.</summary>
public sealed record AdjustmentRow(AdjustmentRecord Record, LineIconKind Icon, string Title, string Detail, string Badge, ProtectionTone Tone, int Index)
{
    public bool CanUndo => Record.CanUndo;
}

/// <summary>Um app usando a internet. Muda no lugar para o botão não fugir do mouse.</summary>
public sealed partial class TrafficRow(string key, string name, ImageSource? icon) : ObservableObject
{
    public string Key { get; } = key;

    public string Name { get; } = name;

    public ImageSource? Icon { get; } = icon;

    public string Initial { get; } = name.Length == 0 ? "?" : name[..1].ToUpperInvariant();

    public IReadOnlyList<string> Paths { get; set; } = [];

    /// <summary>As atualizações do Windows, que dá para limitar em vez de pausar.</summary>
    public bool IsWindows { get; init; }

    [ObservableProperty]
    public partial string Detail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Down { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Up { get; set; } = string.Empty;

    /// <summary>Total baixado e enviado desde que a página abriu.</summary>
    [ObservableProperty]
    public partial string Total { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double Fraction { get; set; }

    /// <summary>Pausado ou limitado pelo Clarion.</summary>
    [ObservableProperty]
    public partial bool IsHeld { get; set; }

    [ObservableProperty]
    public partial string ActionText { get; set; } = string.Empty;
}
