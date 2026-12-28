using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

/// <summary>A ficha técnica, por cima de tudo: a folha pronta, o que entra nela e os botões de salvar e copiar.</summary>
public partial class SheetPopup : UserControl
{
    public SheetPopup()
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
        if (e.Key == Key.Escape && DataContext is HardwareViewModel { IsSheetOpen: true } hardware)
        {
            hardware.CloseSheetCommand.Execute(null);
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }
}
