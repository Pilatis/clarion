using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace Clarion.Setup;

public partial class MainWindow : Window
{
    private readonly bool _uninstall;
    private readonly string _folder;
    private readonly bool _auto;
    private bool _busy;

    /// <param name="uninstallFolder">Pasta a remover, quando rodando como desinstalador.</param>
    /// <param name="auto">Atualização pedida pelo próprio Clarion: instala sem perguntar e abre o app no fim.</param>
    public MainWindow(string? uninstallFolder, bool auto = false)
    {
        InitializeComponent();
        _auto = auto && Installer.HasPayload;
        _uninstall = !Installer.HasPayload;
        _folder = uninstallFolder ?? (Installer.HasPayload ? Installer.DefaultFolder : Installer.InstalledFolder ?? Installer.DefaultFolder);
        FolderText.Text = _folder;
        VersionText.Text = $"Versão {Installer.Version}";

        if (_uninstall)
        {
            Title = "Desinstalar Clarion";
            Headline.Text = "Remover o Clarion deste PC?";
            Body.Text = "O app, os atalhos e a entrada em Aplicativos instalados serão removidos. Seus arquivos pessoais não são tocados.";
            FolderLabel.Text = "Pasta que será apagada";
            MainButton.Content = "Desinstalar";
            MainButton.Style = (Style)FindResource("Danger");
            InstallOptions.Visibility = Visibility.Collapsed;
            UninstallOptions.Visibility = Visibility.Visible;
        }
        else if (Installer.IsInstalled)
        {
            Headline.Text = "Atualizar o Clarion";
            Body.Text = "Já existe um Clarion instalado. A versão nova vai para Arquivos de Programas, substitui a anterior e mantém suas preferências e o histórico.";
            MainButton.Content = "Atualizar";
        }

        Loaded += (_, _) =>
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.25)));
            if (_auto)
            {
                Headline.Text = "Atualizando o Clarion";
                _ = AutoUpdateAsync();
            }
        };
    }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        if (!_busy)
        {
            Close();
        }
    }

    private void OnMain(object sender, RoutedEventArgs e)
    {
        if (Installer.RunningApp().Length > 0)
        {
            Show(RunningPanel);
            return;
        }

        _ = RunAsync();
    }

    /// <summary>Modo atualização: espera o Clarion fechar, instala e abre a versão nova.</summary>
    private async Task AutoUpdateAsync()
    {
        DesktopShortcut.IsChecked = Installer.HasDesktopShortcut;
        await Task.Run(() => Installer.WaitForAppToClose(TimeSpan.FromSeconds(20)));
        var ok = await RunAsync();
        if (ok)
        {
            await Task.Delay(900);
            Installer.Launch(_folder);
            Close();
        }
    }

    private void OnCloseAppAndContinue(object sender, RoutedEventArgs e)
    {
        Installer.CloseRunningApp();
        _ = RunAsync();
    }

    private async Task<bool> RunAsync()
    {
        _busy = true;
        CloseButton.Visibility = Visibility.Hidden;
        ProgressTitle.Text = _uninstall ? "Removendo o Clarion..." : "Instalando o Clarion...";
        Show(ProgressPanel);

        var desktop = DesktopShortcut.IsChecked == true;
        var removeData = RemoveData.IsChecked == true;
        var progress = new Progress<(double Fraction, string Text)>(p =>
        {
            Bar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty,
                new DoubleAnimation(p.Fraction, TimeSpan.FromSeconds(0.2)));
            PercentText.Text = $"{p.Fraction * 100:0}%";
            StepText.Text = p.Text;
        });

        try
        {
            if (_uninstall)
            {
                await Task.Run(() => Installer.Uninstall(_folder, removeData, progress));
                DoneTitle.Text = "Clarion removido";
                DoneBody.Text = "Obrigado por usar. Se quiser voltar, é só rodar o instalador de novo.";
                LaunchNow.Visibility = Visibility.Collapsed;
            }
            else
            {
                await Task.Run(() => Installer.Install(_folder, desktop, progress));
            }

            await Task.Delay(350);
            Show(DonePanel);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            DoneTitle.Text = "Não deu para terminar";
            DoneBody.Text = $"{ex.Message}\nFeche o Clarion e tente de novo.";
            LaunchNow.Visibility = Visibility.Collapsed;
            Show(DonePanel);
            return false;
        }
        finally
        {
            _busy = false;
            CloseButton.Visibility = Visibility.Visible;
        }
    }

    private void OnFinish(object sender, RoutedEventArgs e)
    {
        if (!_uninstall && LaunchNow.IsChecked == true && LaunchNow.Visibility == Visibility.Visible)
        {
            Installer.Launch(_folder);
        }

        if (_uninstall)
        {
            // Apaga esta cópia temporária do desinstalador alguns segundos depois de fechar.
            var self = Process.GetCurrentProcess().MainModule!.FileName;
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 3 127.0.0.1 > nul & del \"{self}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            })?.Dispose();
        }

        Close();
    }

    private void Show(UIElement panel)
    {
        foreach (var p in new UIElement[] { StartPanel, RunningPanel, ProgressPanel, DonePanel })
        {
            p.Visibility = p == panel ? Visibility.Visible : Visibility.Collapsed;
        }

        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.3)));
    }
}
