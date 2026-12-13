using System.Windows;
using System.Windows.Controls;

namespace Clarion.App.Controls;

/// <summary>O símbolo do Clarion: anel com abertura e uma faísca.</summary>
public partial class LogoMark : UserControl
{
    public static readonly DependencyProperty ShowGlowProperty = DependencyProperty.Register(
        nameof(ShowGlow), typeof(bool), typeof(LogoMark),
        new PropertyMetadata(true, (d, e) => ((LogoMark)d).Glow.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed));

    public LogoMark() => InitializeComponent();

    /// <summary>Brilho difuso atrás do anel (desligue em tamanhos muito pequenos).</summary>
    public bool ShowGlow
    {
        get => (bool)GetValue(ShowGlowProperty);
        set => SetValue(ShowGlowProperty, value);
    }
}
