using System.Diagnostics;
using System.Windows;

namespace Clarion.Setup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Sem isso, um erro na abertura fecha o instalador sem mostrar nada.
        DispatcherUnhandledException += (_, args) =>
        {
            ShowCrash(args.Exception);
            args.Handled = true;
            Shutdown(1);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => ShowCrash(args.ExceptionObject as Exception);

        // O desinstalador fica dentro da pasta que vai apagar. Ele se copia para a pasta
        // temporária e continua de lá, para conseguir apagar a pasta inteira.
        if (!Installer.HasPayload && !e.Args.Contains("--from-temp"))
        {
            var self = Process.GetCurrentProcess().MainModule!.FileName;
            var temp = Path.Combine(Path.GetTempPath(), $"clarion-desinstalar-{Guid.NewGuid():N}.exe");
            File.Copy(self, temp);
            var folder = Path.GetDirectoryName(self)!;
            Process.Start(new ProcessStartInfo(temp, $"--from-temp \"{folder}\"") { UseShellExecute = false })?.Dispose();
            Shutdown();
            return;
        }

        var target = e.Args.Length >= 2 && e.Args[0] == "--from-temp" ? e.Args[1] : null;
        try
        {
            new MainWindow(target, auto: e.Args.Contains("--atualizar")).Show();
        }
        catch (Exception error)
        {
            ShowCrash(error);
            Shutdown(1);
        }
    }

    private static void ShowCrash(Exception? error)
    {
        var log = Path.Combine(Path.GetTempPath(), "clarion-setup.log");
        try
        {
            File.WriteAllText(log, $"{DateTime.Now:O}{Environment.NewLine}{error}");
        }
        catch (IOException)
        {
        }

        MessageBox.Show(
            $"O instalador do Clarion encontrou um erro e precisa fechar.{Environment.NewLine}{Environment.NewLine}{error?.Message}{Environment.NewLine}{Environment.NewLine}Detalhes em {log}",
            "Clarion",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}
