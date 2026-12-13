using System.ComponentModel;
using System.Windows;
using Limpador.App.ViewModels;

namespace Limpador.App.Views;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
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
}
