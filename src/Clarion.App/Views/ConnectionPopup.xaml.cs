using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

/// <summary>As janelas da página Conexão, por cima de tudo: otimizar, comparar DNS, reparar e antes e depois.</summary>
public partial class ConnectionPopup : UserControl
{
    public ConnectionPopup()
    {
        InitializeComponent();

        // O teclado entra na janela aberta: Tab anda pelos botões dela e Esc fecha.
        Shade.IsVisibleChanged += (_, _) =>
        {
            if (Shade.IsVisible)
            {
                Dispatcher.BeginInvoke(() => Box.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)), DispatcherPriority.Input);
            }
        };
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key == Key.Escape && DataContext is ConnectionViewModel { IsDialogOpen: true } connection)
        {
            connection.CloseDialogCommand.Execute(null);
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }
}
