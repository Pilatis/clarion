using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Limpador.App.ViewModels;

/// <summary>Cor de destaque de um bloco de número na tela inicial.</summary>
public enum TileTone
{
    Accent,
    Accent2,
    Neutral,
    Warning,
}

/// <summary>O que aparece embaixo do número: barra, minigráfico ou barra dividida por grupo.</summary>
public enum TileVisual
{
    Bar,
    Line,
    Segments,
}

/// <summary>Um bloco pequeno com título, número e barra (ex.: "Lixeira · 640 MB").</summary>
public sealed partial class StatTile(string title, TileTone tone, TileVisual visual = TileVisual.Bar) : ObservableObject
{
    public string Title { get; } = title;

    public TileVisual Visual { get; } = visual;

    /// <summary>Pontos do minigráfico (só para <see cref="TileVisual.Line"/>), de 0 a 100.</summary>
    public ObservableCollection<double> History { get; } = [];

    public int HistoryCapacity { get; init; } = 40;

    /// <summary>Partes da barra dividida (só para <see cref="TileVisual.Segments"/>).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<GroupSummary> Segments { get; set; } = [];

    [ObservableProperty]
    public partial string Value { get; set; } = "-";

    [ObservableProperty]
    public partial string Caption { get; set; } = string.Empty;

    /// <summary>Preenchimento da barra, de 0 a 1.</summary>
    [ObservableProperty]
    public partial double Fraction { get; set; }

    [ObservableProperty]
    public partial TileTone Tone { get; set; } = tone;
}
