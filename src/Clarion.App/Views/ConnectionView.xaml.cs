using System.Windows;
using System.Windows.Controls;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

public partial class ConnectionView : UserControl
{
    private const double NarrowWidth = 900;
    private ConnectionViewModel? _active;

    public ConnectionView()
    {
        InitializeComponent();

        // Contar o uso por app só com a página à vista; na bandeja, para.
        IsVisibleChanged += (_, _) => Follow(IsVisible);
        Loaded += (_, _) => Follow(IsVisible);
        Unloaded += (_, _) => Follow(false);
        SizeChanged += (_, e) => Arrange(e.NewSize.Width);
    }

    private async void Follow(bool visible)
    {
        if (visible && _active is null && DataContext is ConnectionViewModel connection)
        {
            _active = connection;
            await connection.ActivateAsync();
        }
        else if (!visible && _active is { } active)
        {
            _active = null;
            active.Deactivate();
        }
    }

    /// <summary>Em janela estreita, os cartões lado a lado passam a ficar um embaixo do outro.</summary>
    private void Arrange(double width)
    {
        var narrow = width < NarrowWidth;
        Stack(NowCards, UsageCard, narrow, new GridLength(1.35, GridUnitType.Star));
        Stack(HistoryCards, AdjustmentsCard, narrow, new GridLength(1, GridUnitType.Star));
        Grid.SetColumn(Tiles, narrow ? 1 : 2);
        Grid.SetRow(Tiles, narrow ? 1 : 0);
        Tiles.Margin = narrow ? new Thickness(-6, 10, -6, 0) : new Thickness(12, -6, -6, -6);
        Tiles.Columns = narrow ? 4 : 2;
        Tag = narrow ? 2 : 4;
        TilesColumn.Width = narrow ? new GridLength(0) : new GridLength(290);
    }

    private static void Stack(Grid grid, FrameworkElement second, bool narrow, GridLength first)
    {
        grid.ColumnDefinitions[0].Width = narrow ? new GridLength(1, GridUnitType.Star) : first;
        grid.ColumnDefinitions[1].Width = narrow ? new GridLength(0) : new GridLength(20);
        grid.ColumnDefinitions[2].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(second, narrow ? 0 : 2);
        Grid.SetRow(second, narrow ? 1 : 0);
        second.Margin = narrow ? new Thickness(0, 20, 0, 0) : default;
    }
}
