using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

public partial class MainWindow : Window
{
    /// <summary>Abaixo disso, as abas das ferramentas com todos os nomes não cabem ao lado da busca.</summary>
    private const double TabsFullWidth = 1140;

    private readonly MainViewModel _viewModel;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        FitScreen();
        DataContext = _viewModel = viewModel;
        SizeChanged += (_, e) => ToolTabs.Tag = e.NewSize.Width < TabsFullWidth ? "Compact" : null;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsPaletteOpen) && viewModel.IsPaletteOpen)
            {
                // Foco na caixa de busca assim que ela aparece.
                Dispatcher.BeginInvoke(() =>
                {
                    PaletteBox.Focus();
                    Keyboard.Focus(PaletteBox);
                }, System.Windows.Threading.DispatcherPriority.Input);
            }
        };
    }

    /// <summary>
    /// Num notebook de 1366 x 768, ou Full HD com a escala em 150%, a janela é mais alta que a tela:
    /// sem isto ela abriria com a barra de título e o menu para fora.
    /// </summary>
    private void FitScreen()
    {
        var area = SystemParameters.WorkArea;
        MinWidth = Math.Min(MinWidth, area.Width);
        MinHeight = Math.Min(MinHeight, area.Height);
        Width = Math.Min(Width, area.Width);
        Height = Math.Min(Height, area.Height);
    }

    // ---------- Menu lateral: "Ferramentas" com atalho ao passar o mouse ----------

    private DispatcherTimer? _flyoutClose;

    private static ListBoxItem? ItemUnder(ItemsControl list, MouseEventArgs e)
    {
        var hit = list.InputHitTest(e.GetPosition(list)) as DependencyObject;
        while (hit is not null and not ListBoxItem)
        {
            hit = VisualTreeHelper.GetParent(hit);
        }

        return hit as ListBoxItem;
    }

    /// <summary>Clicar num item já marcado ainda navega (ex.: voltar de uma ferramenta para a lista delas).</summary>
    private void OnRailClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemUnder(Rail, e)?.DataContext is NavItem item && ReferenceEquals(item, _viewModel.SelectedItem))
        {
            _viewModel.Navigate(item.Key);
        }

        ToolsFlyout.IsOpen = false;
    }

    private void OnRailMouseMove(object sender, MouseEventArgs e)
    {
        var container = ItemUnder(Rail, e);
        if (container?.DataContext is NavItem { Key: "ferramentas" })
        {
            _flyoutClose?.Stop();
            if (!ToolsFlyout.IsOpen)
            {
                ToolsFlyout.PlacementTarget = container;
                ToolsFlyout.IsOpen = true;
                if (SystemParameters.ClientAreaAnimation && FlyoutCard.RenderTransform is TranslateTransform slide)
                {
                    FlyoutCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.16)));
                    slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-10, 0, TimeSpan.FromSeconds(0.24))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    });
                }
            }
        }
        else if (ToolsFlyout.IsOpen)
        {
            ScheduleFlyoutClose();
        }
    }

    private void OnRailMouseLeave(object sender, MouseEventArgs e) => ScheduleFlyoutClose();

    private void ScheduleFlyoutClose()
    {
        _flyoutClose ??= CreateFlyoutTimer();
        _flyoutClose.Stop();
        _flyoutClose.Start();
    }

    private DispatcherTimer CreateFlyoutTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            var overFlyout = ToolsFlyout.Child is UIElement child && child.IsMouseOver;
            var overItem = ToolsFlyout.PlacementTarget is UIElement target && target.IsMouseOver;
            if (!overFlyout && !overItem)
            {
                ToolsFlyout.IsOpen = false;
            }
        };
        return timer;
    }

    private void OnFlyoutItemClick(object sender, RoutedEventArgs e)
    {
        ToolsFlyout.IsOpen = false;
        if (sender is FrameworkElement { Tag: string key })
        {
            _viewModel.Navigate(key);
        }
    }

    private void OnToolTabClick(object sender, MouseButtonEventArgs e)
    {
        // A seleção da barra segue a página atual; o clique só navega.
        if (sender is ListBox list && ItemUnder(list, e)?.DataContext is NavItem item)
        {
            e.Handled = true;
            _viewModel.Navigate(item.Key);
        }
    }

    /// <summary>Quando true, fechar a janela só esconde (o app continua na bandeja).</summary>
    public bool HideOnClose { get; set; } = true;

    protected override void OnClosing(CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (HideOnClose && !App.ExitRequested)
        {
            e.Cancel = true;
            Hide();
        }

        base.OnClosing(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key == Key.Escape && _viewModel.IsPaletteOpen)
        {
            _viewModel.ClosePaletteCommand.Execute(null);
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }

    private void OnPaletteKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                _viewModel.MoveSelection(1);
                e.Handled = true;
                break;
            case Key.Up:
                _viewModel.MoveSelection(-1);
                e.Handled = true;
                break;
            case Key.Enter:
                _viewModel.RunSelectedCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private void OnPaletteBackdropClick(object sender, MouseButtonEventArgs e) => _viewModel.ClosePaletteCommand.Execute(null);

    private void OnPaletteItemClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PaletteItem item })
        {
            _viewModel.RunItemCommand.Execute(item);
        }
    }
}
