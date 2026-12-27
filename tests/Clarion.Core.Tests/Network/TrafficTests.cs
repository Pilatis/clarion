using Clarion.Core.Network;

namespace Clarion.Core.Tests.Network;

public class TrafficTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 26, 14, 30, 0, TimeSpan.FromHours(-3));

    private static (string, string?)? Describe(int id) => id switch
    {
        1 or 2 => ("chrome", @"C:\chrome.exe"),
        3 => ("steam", @"D:\Steam\steam.exe"),
        _ => null,
    };

    [Fact]
    public void Traffic_is_grouped_by_app_and_sorted()
    {
        var meter = new TrafficMeter();
        meter.Add(1, 1_000_000, received: true);
        meter.Add(2, 1_000_000, received: true);
        meter.Add(2, 500_000, received: false);
        meter.Add(3, 9_000_000, received: true);
        meter.Add(99, 9_000_000, received: true);

        var apps = meter.Read(TimeSpan.FromSeconds(1), Describe);

        Assert.Equal(["steam", "chrome"], apps.Select(a => a.Name));
        Assert.Equal(2_000_000 * 8 * 0.6, apps[1].DownBitsPerSecond, 1);
        Assert.Equal(500_000 * 8 * 0.6, apps[1].UpBitsPerSecond, 1);
        Assert.Equal([@"C:\chrome.exe"], apps[1].Paths);
    }

    [Fact]
    public void Quiet_app_fades_and_then_leaves()
    {
        var meter = new TrafficMeter();
        meter.Add(3, 1_000_000, received: true);
        var first = meter.Read(TimeSpan.FromSeconds(1), Describe)[0].DownBitsPerSecond;
        var second = Assert.Single(meter.Read(TimeSpan.FromSeconds(1), Describe)).DownBitsPerSecond;
        Assert.True(second < first);

        for (var i = 0; i < 9; i++)
        {
            meter.Read(TimeSpan.FromSeconds(1), Describe);
        }

        Assert.Empty(meter.Read(TimeSpan.FromSeconds(1), Describe));
    }

    [Theory]
    [InlineData(@"D:\SteamLibrary\steamapps\common\Counter-Strike\cs2.exe", true)]
    [InlineData(@"C:\Riot Games\VALORANT\live\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe", true)]
    [InlineData(@"C:\Riot Games\Riot Client\RiotClientServices.exe", false)]
    [InlineData(@"C:\Program Files\Epic Games\Launcher\Portal\EpicGamesLauncher.exe", false)]
    [InlineData(@"D:\SteamLibrary\steamapps\common\wallpaper_engine\wallpaper32.exe", false)]
    [InlineData(@"C:\Program Files (x86)\Steam\steam.exe", false)]
    [InlineData(@"C:\Windows\explorer.exe", false)]
    [InlineData(null, false)]
    public void Games_are_recognized_by_their_folder(string? path, bool game) => Assert.Equal(game, GameDetector.IsGame(path));

    [Theory]
    [InlineData(20.0, 140.0, 80_000_000, true)]
    [InlineData(20.0, 140.0, 500_000, false)]
    [InlineData(20.0, 40.0, 80_000_000, false)]
    [InlineData(null, 140.0, 80_000_000, false)]
    public void Full_line_needs_traffic_and_a_much_higher_ping(double? idle, double now, double speed, bool full) =>
        Assert.Equal(full, LineCongestion.IsFull(idle, now, speed));

    [Theory]
    [InlineData(86_400_000, "86 Mb/s")]
    [InlineData(2_640_000, "2,6 Mb/s")]
    [InlineData(10_000, "0 Mb/s")]
    public void Speed_reads_like_an_internet_plan(double bits, string text) => Assert.Equal(text, ConnectionText.Speed(bits));

    [Fact]
    public void Dates_read_like_a_person_would_say()
    {
        Assert.Equal("Hoje, 14:23", ConnectionText.When(s_now.AddMinutes(-7), s_now));
        Assert.Equal("Ontem, 14:30", ConnectionText.When(s_now.AddDays(-1), s_now));
        Assert.Equal("Quinta, 14:30", ConnectionText.When(s_now.AddDays(-2), s_now));
        Assert.Equal("12/12, 14:30", ConnectionText.When(s_now.AddDays(-14), s_now));
        Assert.Equal("Hoje, 14:30", ConnectionText.When(s_now.ToUniversalTime(), s_now));
    }

    [Fact]
    public void Support_report_has_the_evidence_and_the_conclusion()
    {
        var history = new ConnectionHistory()
            .AddDrop(new ConnectionDrop(s_now.AddDays(-10), TimeSpan.FromMinutes(2), DropCause.Operator))
            .AddDrop(new ConnectionDrop(s_now.AddDays(-1), TimeSpan.FromMinutes(2), DropCause.Operator));
        var reading = new PathReading(true, true, new(60, 60, 3, 1, 8), PingStats.Empty, new(60, 54, 160, 50, 400));

        var report = ConnectionText.SupportReport(reading, s_now, new WifiSignal(72, 2437), history, s_now);

        Assert.Contains("Até a internet: ping 160 ms, oscilação 50 ms, perda 10% (60 medidas)", report, StringComparison.Ordinal);
        Assert.Contains("Até a operadora: sem resposta ao teste", report, StringComparison.Ordinal);
        Assert.Contains("até o roteador está bom", report, StringComparison.Ordinal);
        Assert.Contains("Quedas nos últimos 7 dias: 1", report, StringComparison.Ordinal);
        Assert.Contains("- 25/12 14:30, por 2 min.", report, StringComparison.Ordinal);
        Assert.Contains("72% em 2,4 GHz", report, StringComparison.Ordinal);
    }

    [Fact]
    public void Day_summary_covers_calm_and_troubled_days()
    {
        var empty = new ConnectionHistory();
        Assert.StartsWith("Ainda não há medições", ConnectionText.DaySummary(empty.LastDay(s_now)), StringComparison.Ordinal);

        var calm = empty.AddPing(s_now, 20, false);
        Assert.Equal("Nas últimas 24 horas, a internet ficou estável", ConnectionText.DaySummary(calm.LastDay(s_now)));

        var drop = calm.AddDrop(new ConnectionDrop(s_now, TimeSpan.FromSeconds(9), DropCause.Wifi));
        Assert.Equal("Nas últimas 24 horas, a internet caiu 1 vez", ConnectionText.DaySummary(drop.LastDay(s_now)));
    }
}
