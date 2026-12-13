using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Limpador.App.ViewModels;

namespace Limpador.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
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
