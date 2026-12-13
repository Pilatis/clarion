using System.Windows;
using Limpador.App.Services;

namespace Limpador.App.Views;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(ConfirmRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        InitializeComponent();
        Title = request.Title;
        TitleText.Text = request.Title;
        MessageText.Text = request.Message;
        DetailsList.ItemsSource = request.Details;
        WarningsList.ItemsSource = request.Warnings;
        WarningsList.Visibility = request.Warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ConfirmButton.Content = request.ConfirmText;
        CancelButton.Content = request.CancelText;

        // O foco começa em Cancelar: Enter sozinho nunca apaga nada.
        Loaded += (_, _) => CancelButton.Focus();
    }

    private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
