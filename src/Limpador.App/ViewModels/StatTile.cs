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

/// <summary>Um bloco pequeno com título, número e barra (ex.: "Lixeira · 640 MB").</summary>
public sealed partial class StatTile(string title, TileTone tone) : ObservableObject
{
    public string Title { get; } = title;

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
