using System.Diagnostics;
using System.Windows;

namespace Clarion.Setup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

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
        new MainWindow(target).Show();
    }
}
