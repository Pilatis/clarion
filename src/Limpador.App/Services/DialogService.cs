using System.Windows;
using Limpador.App.Views;

namespace Limpador.App.Services;

/// <summary>Pedido de confirmação mostrado antes de qualquer exclusão.</summary>
public sealed record ConfirmRequest(
    string Title,
    string Message,
    IReadOnlyList<string> Details,
    IReadOnlyList<string> Warnings,
    string ConfirmText,
    string CancelText = "Cancelar");

public sealed class DialogService(ThemeService theme)
{
    public bool Confirm(ConfirmRequest request)
    {
        var dialog = new ConfirmDialog(request)
        {
            Owner = Application.Current.MainWindow is { IsVisible: true } owner ? owner : null,
        };
        theme.Attach(dialog);
        return dialog.ShowDialog() == true;
    }
}
