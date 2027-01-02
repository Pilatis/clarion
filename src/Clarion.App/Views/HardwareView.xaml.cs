using System.Windows;
using System.Windows.Controls;
using Clarion.App.Controls;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

public partial class HardwareView : UserControl
{
    private const double NarrowWidth = 900;

    public HardwareView()
    {
        InitializeComponent();
        Arrange(NarrowWidth);

        // As leituras de 5 em 5 segundos só com a página à vista.
        WhileVisible.Run<HardwareViewModel>(this, vm => vm.Activate(), vm => vm.Deactivate());
        SizeChanged += (_, e) => Arrange(e.NewSize.Width);
    }

    /// <summary>Em janela estreita, os cartões lado a lado passam a ficar um embaixo do outro.</summary>
    private void Arrange(double width)
    {
        var narrow = width < NarrowWidth;
        Tag = narrow ? 1 : 2;
        Tiles.Tag = narrow ? 4 : 2;
        Grid.SetColumn(Tiles, narrow ? 0 : 2);
        Grid.SetColumnSpan(Tiles, narrow ? 3 : 1);
        Grid.SetRow(Tiles, narrow ? 1 : 0);
        Tiles.Margin = narrow ? new Thickness(-6, 14, -6, -6) : new Thickness(12, -6, -6, -6);
        TilesColumn.Width = new GridLength(narrow ? 0 : 330);
        Stack(HealthCards, SignalsCard, narrow);
        Stack(HistoryCards, UseCard, narrow);
    }

    private static void Stack(Grid grid, FrameworkElement second, bool narrow)
    {
        grid.ColumnDefinitions[1].Width = new GridLength(narrow ? 0 : 20);
        grid.ColumnDefinitions[2].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(second, narrow ? 0 : 2);
        Grid.SetRow(second, narrow ? 1 : 0);
        second.Margin = narrow ? new Thickness(0, 20, 0, 0) : default;
    }
}
