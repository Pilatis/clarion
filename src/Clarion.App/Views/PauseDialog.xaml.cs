using System.Windows;
using Clarion.Core.Security;

namespace Clarion.App.Views;

/// <summary>Pergunta por quanto tempo a proteção do Clarion fica desligada.</summary>
public partial class PauseDialog : Window
{
    public PauseDialog(bool antivirusOn)
    {
        InitializeComponent();
        HourOption.Tag = $"Volta sozinha às {DateTime.Now.AddHours(1):HH:mm}";
        AntivirusText.Text = antivirusOn
            ? "O antivírus do Windows continua ligado. Ele só pode ser desligado na Segurança do Windows."
            : "Isto só desliga o Clarion. O antivírus do Windows é controlado na Segurança do Windows.";

        // O foco começa em manter: Enter sozinho nunca desliga nada.
        Loaded += (_, _) => KeepButton.Focus();
    }

    public PauseMode Mode => RestartOption.IsChecked == true ? PauseMode.UntilRestart
        : ForeverOption.IsChecked == true ? PauseMode.UntilTurnedOn
        : PauseMode.OneHour;

    private void OnTurnOff(object sender, RoutedEventArgs e) => DialogResult = true;
}
