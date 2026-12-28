using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Clarion.App.Views;

/// <summary>A configuração do PC: as peças em volta da placa-mãe e tudo sobre a que foi escolhida.</summary>
public partial class HardwareSpecs : UserControl
{
    private const double NarrowWidth = 860;

    public HardwareSpecs()
    {
        InitializeComponent();
        Arrange(NarrowWidth);
        SizeChanged += (_, e) => Arrange(e.NewSize.Width);
    }

    private void Arrange(double width)
    {
        var narrow = width < NarrowWidth;
        Tag = narrow ? 2 : 3;
        Top.ColumnDefinitions[1].Width = new GridLength(narrow ? 0 : 20);
        Top.ColumnDefinitions[2].Width = new GridLength(narrow ? 0 : 364);
        Grid.SetColumn(Detail, narrow ? 0 : 2);
        Grid.SetRow(Detail, narrow ? 1 : 0);
        Detail.Margin = narrow ? new Thickness(0, 20, 0, 0) : default;
    }

    private void OnPartChanged(object sender, DataTransferEventArgs e)
    {
        var panel = (FrameworkElement)sender;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var time = TimeSpan.FromSeconds(0.28);
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease });
        panel.RenderTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(18, 0, time) { EasingFunction = ease });
    }
}
