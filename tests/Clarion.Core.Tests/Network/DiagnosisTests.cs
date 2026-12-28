using System.Net;
using Clarion.Core.Network;

namespace Clarion.Core.Tests.Network;

public class DiagnosisTests
{
    private static readonly PingStats s_goodRouter = new(60, 60, 3, 1, 8);

    private static PathReading Reading(PingStats router, PingStats op, PingStats internet, bool onlineWithoutPing = false) =>
        new(true, true, router, op, internet, onlineWithoutPing);

    [Fact]
    public void Stats_measure_average_jitter_and_loss()
    {
        var stats = PingStats.From([10, 20, null, 10, 40]);

        Assert.Equal(5, stats.Sent);
        Assert.Equal(20, stats.AverageMs);
        Assert.Equal((10 + 10 + 30) / 3.0, stats.JitterMs, 5);
        Assert.Equal(20, stats.LossPercent);
        Assert.Equal(40, stats.MaximumMs);
    }

    [Fact]
    public void No_samples_or_no_replies_do_not_break_the_math()
    {
        Assert.False(PingStats.From([]).HasReplies);
        Assert.Equal(0, PingStats.From([]).LossPercent);
        Assert.Equal(100, PingStats.From([null, null]).LossPercent);
        Assert.Equal(double.PositiveInfinity, PingStats.From([null]).Score);
    }

    [Fact]
    public void Everything_fast_is_great()
    {
        var result = Diagnosis.From(Reading(s_goodRouter, new(60, 60, 10, 2, 20), new(60, 60, 15, 2, 25)));

        Assert.Equal(new Diagnosis(Verdict.Great, SegmentState.Good, SegmentState.Good, SegmentState.Good), result);
    }

    [Fact]
    public void Delay_that_starts_at_the_router_blames_only_the_first_segment()
    {
        var result = Diagnosis.From(Reading(new(60, 58, 38, 30, 200), new(60, 58, 47, 31, 210), new(60, 58, 52, 41, 220)));

        Assert.Equal(Verdict.LocalNetwork, result.Verdict);
        Assert.Equal(SegmentState.Unstable, result.Router);
        Assert.Equal(SegmentState.Good, result.Operator);
        Assert.Equal(SegmentState.Good, result.Internet);
    }

    [Fact]
    public void Good_router_and_bad_internet_points_to_the_operator()
    {
        var result = Diagnosis.From(Reading(s_goodRouter, new(60, 55, 90, 40, 300), new(60, 54, 160, 50, 400)));

        Assert.Equal(Verdict.Operator, result.Verdict);
        Assert.Equal(SegmentState.Good, result.Router);
        Assert.Equal(SegmentState.Bad, result.Internet);
    }

    [Fact]
    public void Slow_operator_equipment_is_not_blamed_when_the_internet_is_fine()
    {
        var result = Diagnosis.From(Reading(s_goodRouter, new(60, 40, 150, 60, 500), new(60, 60, 15, 2, 25)));

        Assert.Equal(Verdict.Great, result.Verdict);
        Assert.Equal(SegmentState.Good, result.Operator);
    }

    [Fact]
    public void Silent_router_with_good_internet_is_great_and_not_a_fault()
    {
        var result = Diagnosis.From(Reading(new(60, 0, 0, 0, 0), PingStats.Empty, new(60, 60, 15, 2, 25)));

        Assert.Equal(Verdict.Great, result.Verdict);
        Assert.Equal(SegmentState.NotMeasured, result.Router);
    }

    [Fact]
    public void Silent_router_with_bad_internet_blames_nobody()
    {
        var result = Diagnosis.From(Reading(new(60, 0, 0, 0, 0), PingStats.Empty, new(60, 50, 200, 80, 900)));

        Assert.Equal(Verdict.Inconclusive, result.Verdict);
    }

    [Fact]
    public void Internet_that_works_but_ignores_the_test_blames_nobody()
    {
        var result = Diagnosis.From(Reading(new(60, 0, 0, 0, 0), PingStats.Empty, new(60, 0, 0, 0, 0), onlineWithoutPing: true));

        Assert.Equal(Verdict.Inconclusive, result.Verdict);
    }

    [Fact]
    public void Outages_are_told_apart()
    {
        var silent = new PingStats(60, 0, 0, 0, 0);

        Assert.Equal(Verdict.OperatorDown, Diagnosis.From(Reading(s_goodRouter, PingStats.Empty, silent)).Verdict);
        Assert.Equal(Verdict.RouterDown, Diagnosis.From(Reading(silent, PingStats.Empty, silent)).Verdict);
        Assert.Equal(Verdict.NoNetwork, Diagnosis.From(new PathReading(false, false, silent, silent, silent)).Verdict);
    }

    [Fact]
    public void One_lost_reply_is_normal()
    {
        Assert.Equal(SegmentState.Good, Diagnosis.Rate(new PingStats(60, 59, 3, 1, 8), 12, 40));
        Assert.Equal(SegmentState.Unstable, Diagnosis.Rate(new PingStats(60, 58, 3, 1, 8), 12, 40));
        Assert.Equal(SegmentState.Bad, Diagnosis.Rate(new PingStats(60, 50, 3, 1, 8), 12, 40));
    }

    [Fact]
    public void Dns_query_has_the_expected_bytes()
    {
        var query = DnsMessage.BuildQuery(0x1234, "uol.com.br");

        Assert.Equal(
            [0x12, 0x34, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 3, (byte)'u', (byte)'o', (byte)'l', 3, (byte)'c', (byte)'o', (byte)'m', 2, (byte)'b', (byte)'r', 0, 0, 1, 0, 1],
            query);
    }

    [Fact]
    public void Dns_answer_must_match_the_question_and_carry_an_address()
    {
        byte[] reply = [0x12, 0x34, 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0];

        Assert.True(DnsMessage.IsAnswer(reply, 0x1234));
        Assert.False(DnsMessage.IsAnswer(reply, 0x9999));
        Assert.False(DnsMessage.IsAnswer([0x12, 0x34, 0x81, 0x83, 0, 1, 0, 0, 0, 0, 0, 0], 0x1234));
        Assert.False(DnsMessage.IsAnswer([0x12], 0x1234));
    }

    [Fact]
    public void Dns_changes_only_when_the_gain_is_noticeable()
    {
        var cloudflare = DnsProvider.Find("cloudflare")!;
        var google = DnsProvider.Find("google")!;

        Assert.Equal(cloudflare, DnsChoice.Better([new(null, 34), new(google, 16), new(cloudflare, 11)])?.Provider);
        Assert.Null(DnsChoice.Better([new(null, 15), new(cloudflare, 11)]));
        Assert.Null(DnsChoice.Better([new(null, 100), new(cloudflare, 90)]));
        Assert.Null(DnsChoice.Better([new(null, 15), new(cloudflare, null)]));
        Assert.Equal(cloudflare, DnsChoice.Better([new(null, null), new(cloudflare, 90)])?.Provider);
    }

    [Fact]
    public void Dns_typical_time_ignores_one_slow_reply_but_needs_most_of_them()
    {
        Assert.Equal(12, DnsChoice.Typical([10, 12, 900]));
        Assert.Null(DnsChoice.Typical([10, null, null]));
        Assert.Null(DnsChoice.Typical([]));
    }

    [Theory]
    [InlineData("1.1.1.1", "cloudflare")]
    [InlineData("2001:4860:4860:0:0:0:0:8888", "google")]
    [InlineData("192.168.0.1", null)]
    [InlineData(null, null)]
    public void Known_dns_is_recognized_by_address(string? address, string? key) =>
        Assert.Equal(key, DnsProvider.ByAddress(address)?.Key);

    [Fact]
    public void Band_option_is_found_in_english_and_portuguese()
    {
        AdapterProperty intel = new("RoamingPreferredBandType", "Preferred Band", "0", ["0", "1", "2"], ["1. No Preference", "2. Prefer 2.4GHz band", "3. Prefer 5GHz band"]);
        AdapterProperty portuguese = new("PreferBand", "Banda preferida", "2", ["0", "1", "2"], ["Sem preferência", "Preferir 2,4 GHz", "Preferir 5,2 GHz"]);

        Assert.Equal(new BandPreference("RoamingPreferredBandType", "0", "2"), BandPreference.Find([intel]));
        Assert.True(BandPreference.Find([portuguese])!.AlreadyPrefersFive);
    }

    [Fact]
    public void Options_that_force_or_only_describe_a_band_are_not_used()
    {
        Assert.Null(BandPreference.Find(
        [
            new("ChannelWidth52", "Channel Width for 5GHz", "1", ["0", "1"], ["20MHz", "Auto"]),
            new("PreferredBand", "Preferred Band", "0", ["0", "1"], ["Auto", "5GHz only"]),
            new("PreferredBand", "Preferred Band", "0", ["0", "1"], ["2.4GHz and 5GHz", "Prefer 6GHz"]),
            new("PreferredBand", "Preferred Band", null, ["0", "1"], ["Auto", "Prefer 5GHz"]),
        ]));
    }

    [Theory]
    [InlineData(2437, "2,4 GHz")]
    [InlineData(5180, "5 GHz")]
    [InlineData(6115, "6 GHz")]
    [InlineData(5180000, "5 GHz")]
    [InlineData(0, null)]
    public void Band_comes_from_the_frequency_in_either_unit(long frequency, string? band) =>
        Assert.Equal(band, new WifiSignal(70, WifiSignal.NormalizeMhz(frequency)).Band);

    [Theory]
    [InlineData(6, 2437)]
    [InlineData(14, 2484)]
    [InlineData(36, 5180)]
    [InlineData(0, null)]
    public void Channel_becomes_frequency(long channel, int? mhz) => Assert.Equal(mhz, WifiSignal.FrequencyFromChannel(channel));

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("172.32.0.1", true)]
    [InlineData("2606:4700:4700::1111", true)]
    [InlineData("192.168.1.10", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("239.255.255.250", false)]
    [InlineData("fe80::1", false)]
    [InlineData("::1", false)]
    [InlineData("::ffff:192.168.0.2", false)]
    public void Home_traffic_does_not_count_as_internet(string address, bool internet) =>
        Assert.Equal(internet, TrafficMeter.IsInternet(IPAddress.Parse(address), IPAddress.Parse(address.Contains(':', StringComparison.Ordinal) && !address.StartsWith("::ffff:", StringComparison.Ordinal) ? "2804:14c:1:2::10" : "192.168.0.10")));
}
