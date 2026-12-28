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
    public void Apps_show_every_byte_and_the_exact_speed()
    {
        var meter = new TrafficMeter(start: 100);
        for (var second = 101; second <= 110; second++)
        {
            meter.Add(1, 1_000, received: true, second);
            meter.Add(2, 500, received: false, second);
            meter.Add(3, 9_000, received: true, second);
            meter.Add(99, 70, received: true, second);
        }

        var apps = meter.Read(now: 111, Describe);

        Assert.Equal(["steam", "chrome", TrafficMeter.Closed], apps.Select(a => a.Name));
        Assert.Equal((10_000, 5_000), (apps[1].DownBytes, apps[1].UpBytes));
        Assert.Equal((8_000.0, 4_000.0), (apps[1].DownBitsPerSecond, apps[1].UpBitsPerSecond));
        Assert.Equal([@"C:\chrome.exe"], apps[1].Paths);

        // Quem já fechou continua na soma: nenhum byte some.
        Assert.Equal(700, apps[2].DownBytes);
    }

    [Fact]
    public void Speed_goes_to_zero_but_the_total_stays()
    {
        var meter = new TrafficMeter(start: 100);
        meter.Add(3, 3_000, received: true, second: 105);

        Assert.Equal(8_000, Assert.Single(meter.Read(107, Describe)).DownBitsPerSecond);
        Assert.Equal(8_000, Assert.Single(meter.Read(109, Describe)).DownBitsPerSecond);
        var later = Assert.Single(meter.Read(110, Describe));
        Assert.Equal((0.0, 3_000), (later.DownBitsPerSecond, later.DownBytes));
        Assert.Equal(3_000, Assert.Single(meter.Read(500, Describe)).DownBytes);
    }

    [Fact]
    public void Late_events_still_count()
    {
        var meter = new TrafficMeter(start: 100);
        meter.Read(105, Describe);
        meter.Add(3, 1_000, received: true, second: 102);

        Assert.Equal(1_000, Assert.Single(meter.Read(106, Describe)).DownBytes);
    }

    [Theory]
    [InlineData("192.168.0.10", "142.250.1.1", true)]
    [InlineData("192.168.0.10", "192.168.0.1", false)]
    [InlineData("192.168.0.10", "239.255.255.250", false)]
    [InlineData("200.10.10.10", "255.255.255.255", false)]
    [InlineData("127.0.0.1", "127.0.0.1", false)]
    [InlineData("100.70.0.1", "100.70.0.2", false)]
    [InlineData("::ffff:192.168.0.10", "::ffff:8.8.8.8", true)]
    [InlineData("2804:14c:1:2::10", "2800:3f0:4001::200e", true)]
    [InlineData("2804:14c:1:2::10", "2804:14c:1:2::99", false)]
    [InlineData("2804:14c:1:2::10", "ff02::fb", false)]
    [InlineData("fe80::1", "fe80::2", false)]
    public void Only_the_internet_counts_and_not_the_house(string one, string other, bool internet)
    {
        Assert.Equal(internet, TrafficMeter.IsInternet(System.Net.IPAddress.Parse(one), System.Net.IPAddress.Parse(other)));
        Assert.Equal(internet, TrafficMeter.IsInternet(System.Net.IPAddress.Parse(other), System.Net.IPAddress.Parse(one)));
    }

    [Fact]
    public void Adapter_speed_uses_the_time_between_the_two_readings()
    {
        var first = new AdapterBytes("a", 1_000, 500, TimeSpan.FromSeconds(10));

        var traffic = new AdapterBytes("a", 3_500, 750, TimeSpan.FromSeconds(12)).Since(first)!;

        Assert.Equal((10_000.0, 1_000.0), (traffic.DownBitsPerSecond, traffic.UpBitsPerSecond));
        Assert.Null(first.Since(null));
        Assert.Null(first.Since(first));
        Assert.Null(new AdapterBytes("b", 3_500, 750, TimeSpan.FromSeconds(12)).Since(first));
        Assert.Null(new AdapterBytes("a", 10, 0, TimeSpan.FromSeconds(12)).Since(first));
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
    [InlineData(0, "0 b/s")]
    [InlineData(0.4, "1 b/s")]
    [InlineData(640, "640 b/s")]
    [InlineData(10_000, "10,0 kb/s")]
    [InlineData(49_000, "49,0 kb/s")]
    [InlineData(999_600, "1,00 Mb/s")]
    [InlineData(2_644_000, "2,64 Mb/s")]
    [InlineData(9_997_000, "10,0 Mb/s")]
    [InlineData(86_440_000, "86,4 Mb/s")]
    [InlineData(99_960_000, "100 Mb/s")]
    [InlineData(412_300_000, "412 Mb/s")]
    [InlineData(1_250_000_000, "1,25 Gb/s")]
    public void Speed_never_hides_a_small_number(double bits, string text) => Assert.Equal(text, ConnectionText.Speed(bits));

    [Fact]
    public void Small_ping_and_loss_never_read_as_zero()
    {
        Assert.Equal("menos de 1 ms", ConnectionText.Ms(0));
        Assert.Equal("3,4 ms", ConnectionText.Ms(3.4));
        Assert.Equal("10 ms", ConnectionText.Ms(9.97));
        Assert.Equal("0%", ConnectionText.Percent(0));
        Assert.Equal("menos de 0,1%", ConnectionText.Percent(0.02));
        Assert.Equal("1,3%", ConnectionText.Percent(1.25));
    }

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
    public void Summary_covers_calm_troubled_and_barely_measured_days()
    {
        const string day = "Nas últimas 24 horas";
        var history = new ConnectionHistory();
        Assert.StartsWith("Ainda não há medições", ConnectionText.Summary(history.LastDay(s_now), day), StringComparison.Ordinal);

        var blocked = history.Add(new ConnectionSample(s_now) { Covered = TimeSpan.FromHours(1) });
        Assert.EndsWith("esta rede não responde ao ping", ConnectionText.Summary(blocked.LastDay(s_now), day), StringComparison.Ordinal);

        history = history.Add(new ConnectionSample(s_now, 20));
        Assert.Equal("Nas últimas 24 horas, medi pouco tempo para dizer como foi", ConnectionText.Summary(history.LastDay(s_now), day));

        for (var i = 0; i < HourReading.EnoughSamples; i++)
        {
            history = history.Add(new ConnectionSample(s_now, 20));
        }

        Assert.Equal("Nas últimas 24 horas, a internet ficou estável", ConnectionText.Summary(history.LastDay(s_now), day));

        history = history.AddDrop(new ConnectionDrop(s_now, TimeSpan.FromSeconds(9), DropCause.Wifi));
        Assert.Equal("Nas últimas 24 horas, a internet caiu 1 vez", ConnectionText.Summary(history.LastDay(s_now), day));
    }
}
