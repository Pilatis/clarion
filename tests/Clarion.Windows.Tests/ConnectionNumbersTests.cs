using System.Diagnostics;
using System.Globalization;
using Clarion.App.Services.Connection;
using Clarion.Core.Network;
using Xunit.Abstractions;

namespace Clarion.Windows.Tests;

/// <summary>
/// Compara os números da página Conexão com referências que não passam pelo Clarion: o tamanho de
/// um arquivo baixado e o contador que o PowerShell do Windows mostra.
/// </summary>
public class ConnectionNumbersTests(ITestOutputHelper output)
{
    private const string File = "https://api.nuget.org/v3-flatcontainer/microsoft.diagnostics.tracing.traceevent/3.2.8/microsoft.diagnostics.tracing.traceevent.3.2.8.nupkg";

    [Fact]
    public async Task Bytes_per_app_and_per_adapter_match_the_file_and_windows()
    {
        var adapter = AdapterInfo.Find();
        Assert.NotNull(adapter);
        using var traffic = new AppTrafficSource();
        var windowsBefore = WindowsCounter(adapter.Name);
        var before = adapter.ReadBytes()!;
        Assert.True(traffic.StartListening());
        await Task.Delay(1500);

        long size = 0;
        using (var client = new HttpClient())
        {
            for (var i = 0; i < 6; i++)
            {
                size += (await client.GetByteArrayAsync(new Uri(File))).Length;
            }
        }

        await Task.Delay(3500);
        var reading = traffic.Read();
        var counted = adapter.ReadBytes()!.Since(before)!;
        var windows = WindowsCounter(adapter.Name) - windowsBefore;
        var name = Process.GetCurrentProcess().ProcessName;
        foreach (var app in reading.Apps)
        {
            output.WriteLine($"{app.Name}: {app.DownBytes:N0} / {app.UpBytes:N0} {string.Join(';', app.Paths)}");
        }

        output.WriteLine($"arquivo {size:N0}; adaptador {counted.DownBytes:N0}; PowerShell {windows:N0}; completo {reading.IsComplete}");

        Assert.True(reading.IsComplete);

        // O app recebe o arquivo mais a criptografia, que é menos de 2%.
        var mine = Assert.Single(reading.Apps, a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        Assert.InRange(mine.DownBytes, size, size * 1.02);

        // O adaptador conta também os cabeçalhos de cada pacote e o resto do Windows.
        var apps = reading.Apps.Sum(a => a.DownBytes);
        Assert.InRange(counted.DownBytes, apps, apps * 1.1);
        Assert.InRange(windows, counted.DownBytes, counted.DownBytes * 1.02);
    }

    [Fact]
    public async Task Speed_matches_the_bytes_that_passed()
    {
        using var traffic = new AppTrafficSource();
        Assert.True(traffic.StartListening());
        using var client = new HttpClient();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var download = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                await client.GetByteArrayAsync(new Uri(File));
            }
        });

        await Task.Delay(1000);
        var adapter = AdapterInfo.Find()!;
        var first = adapter.ReadBytes()!;
        var last = first;
        double sum = 0;
        for (var i = 0; i < 8; i++)
        {
            await Task.Delay(1000);
            var now = adapter.ReadBytes()!;
            var second = now.Since(last)!;
            sum += second.DownBitsPerSecond * second.Elapsed.TotalSeconds / 8;
            var apps = traffic.Read().Apps.Sum(a => a.DownBitsPerSecond);
            output.WriteLine($"adaptador {ConnectionText.Speed(second.DownBitsPerSecond)}; apps (3 s) {ConnectionText.Speed(apps)}");
            last = now;
        }

        await download;
        Assert.Equal(last.Down - first.Down, sum, 1.0);
    }

    [Fact]
    public async Task Glance_works_even_where_ping_is_blocked()
    {
        var glance = await new ConnectionProbe(TimeProvider.System).GlanceAsync(CancellationToken.None);
        output.WriteLine(glance.ToString());
        Assert.True(glance.Online);
        Assert.NotNull(glance.Bytes);
    }

    private static long WindowsCounter(string adapter)
    {
        using var shell = Process.Start(new ProcessStartInfo("powershell", $"-NoProfile -Command \"(Get-NetAdapterStatistics -Name '{adapter}').ReceivedBytes\"") { RedirectStandardOutput = true })!;
        var text = shell.StandardOutput.ReadToEnd();
        shell.WaitForExit();
        return long.Parse(text.Trim(), CultureInfo.InvariantCulture);
    }
}
