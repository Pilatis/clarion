using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Clarion.Core.Network;

namespace Clarion.App.Services.Connection;

/// <summary>Mede a conexão. Só faz perguntas à rede; não muda nada no PC.</summary>
public interface IConnectionProbe : IConnectionMeter
{
    AdapterInfo? FindAdapter();

    WifiSignal? ReadSignal(AdapterInfo adapter);

    Task<ConnectionGlance> GlanceAsync(CancellationToken cancellation);

    /// <summary>Mede só até o roteador.</summary>
    Task<PathReading> PingRouterAsync(AdapterInfo? adapter, TimeSpan duration, CancellationToken cancellation);

    /// <summary>Mede todos os pontos ao mesmo tempo, para um engasgo no Wi-Fi não parecer culpa da operadora.</summary>
    Task<PathReading> PingPathAsync(AdapterInfo? adapter, TimeSpan duration, CancellationToken cancellation);

    /// <summary>Compara o DNS em uso (sem serviço) com os conhecidos.</summary>
    Task<IReadOnlyList<DnsTiming>> TimeDnsAsync(AdapterInfo? adapter, CancellationToken cancellation);

    Task<bool> IsOnlineAsync(CancellationToken cancellation);
}

/// <inheritdoc cref="IConnectionProbe"/>
public sealed partial class ConnectionProbe(TimeProvider time) : IConnectionProbe
{
    private static readonly IPAddress[] s_targets = [IPAddress.Parse("1.1.1.1"), IPAddress.Parse("8.8.8.8")];
    private static readonly string[] s_sites = ["google.com", "youtube.com", "instagram.com", "whatsapp.com", "mercadolivre.com.br", "microsoft.com"];
    private static readonly TimeSpan s_interval = TimeSpan.FromMilliseconds(125);
    private const int PingTimeout = 1000;
    private const int DnsTimeout = 1000;

    /// <summary>Endereço que as olhadas medem. Só troca se ele parar de responder e o outro não.</summary>
    private int _target;
    private int _silences;

    public AdapterInfo? FindAdapter() => AdapterInfo.Find();

    public WifiSignal? ReadSignal(AdapterInfo adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        if (!adapter.IsWifi || !Guid.TryParse(adapter.Id, out var id))
        {
            return null;
        }

        using var wlan = WlanApi.Open();
        return wlan?.ReadSignal(id);
    }

    public async Task<ConnectionGlance> GlanceAsync(CancellationToken cancellation)
    {
        var adapter = FindAdapter();
        var now = time.GetLocalNow();
        if (adapter is null)
        {
            return new ConnectionGlance(now, false, false, false, false, null);
        }

        var router = adapter.Gateway is { } gateway ? PingAsync(gateway) : Task.FromResult<double?>(null);
        var internet = await PingAsync(s_targets[_target]).ConfigureAwait(false);
        var online = internet is not null;
        if (online)
        {
            _silences = 0;
        }
        else
        {
            // O outro endereço só diz se há internet: misturar os dois tempos esconderia a perda.
            var other = await PingAsync(s_targets[1 - _target]).ConfigureAwait(false) is not null;
            if (other && ++_silences >= ConnectionRecorder.BlockedAfter)
            {
                (_target, _silences) = (1 - _target, 0);
            }

            cancellation.ThrowIfCancellationRequested();
            online = other || await CanConnectAsync(cancellation).ConfigureAwait(false);
        }

        cancellation.ThrowIfCancellationRequested();
        return new ConnectionGlance(
            now, true, adapter.IsWifi, await router.ConfigureAwait(false) is not null, online, internet, adapter.ReadBytes(), ReadSignal(adapter)?.QualityPercent);
    }

    public async Task<PathReading> PingRouterAsync(AdapterInfo? adapter, TimeSpan duration, CancellationToken cancellation)
    {
        var router = await SeriesAsync(adapter?.Gateway, duration, cancellation).ConfigureAwait(false);
        return new PathReading(adapter is not null, adapter?.IsWifi == true, router, PingStats.Empty, PingStats.Empty);
    }

    public async Task<PathReading> PingPathAsync(AdapterInfo? adapter, TimeSpan duration, CancellationToken cancellation)
    {
        if (adapter is null)
        {
            return new PathReading(false, false, PingStats.Empty, PingStats.Empty, PingStats.Empty);
        }

        var target = await PingAsync(s_targets[0]).ConfigureAwait(false) is not null ? s_targets[0] : s_targets[1];
        var hop = await FindOperatorAsync(target, adapter.Gateway, cancellation).ConfigureAwait(false);
        var router = SeriesAsync(adapter.Gateway, duration, cancellation);
        var first = SeriesAsync(hop, duration, cancellation);
        var internet = SeriesAsync(target, duration, cancellation);
        await Task.WhenAll(router, first, internet).ConfigureAwait(false);
        var reading = new PathReading(true, adapter.IsWifi, await router.ConfigureAwait(false), await first.ConfigureAwait(false), await internet.ConfigureAwait(false));
        return reading.Internet.HasReplies ? reading : reading with { OnlineWithoutPing = await CanConnectAsync(cancellation).ConfigureAwait(false) };
    }

    public async Task<PingStats> MeasureAsync(CancellationToken cancellation)
    {
        // Logo depois de reconectar, o Wi-Fi ainda está se acertando.
        await Task.Delay(TimeSpan.FromSeconds(1.5), cancellation).ConfigureAwait(false);
        var stats = await SeriesAsync(s_targets[0], TimeSpan.FromSeconds(7), cancellation).ConfigureAwait(false);
        return stats.HasReplies ? stats : await SeriesAsync(s_targets[1], TimeSpan.FromSeconds(7), cancellation).ConfigureAwait(false);
    }

    public Task<double?> MeasureDnsAsync(CancellationToken cancellation) => TimeCurrentDnsAsync(FindAdapter(), cancellation);

    public async Task<bool> WaitOnlineAsync(TimeSpan limit, CancellationToken cancellation)
    {
        var clock = Stopwatch.StartNew();
        do
        {
            cancellation.ThrowIfCancellationRequested();
            if (await IsOnlineAsync(cancellation).ConfigureAwait(false))
            {
                return true;
            }

            await Task.Delay(700, cancellation).ConfigureAwait(false);
        }
        while (clock.Elapsed < limit);
        return false;
    }

    public async Task<bool> IsOnlineAsync(CancellationToken cancellation) =>
        FindAdapter() is not null
        && (await PingAsync(s_targets[0]).ConfigureAwait(false) is not null
            || await PingAsync(s_targets[1]).ConfigureAwait(false) is not null
            || await CanConnectAsync(cancellation).ConfigureAwait(false));

    public async Task<IReadOnlyList<DnsTiming>> TimeDnsAsync(AdapterInfo? adapter, CancellationToken cancellation)
    {
        var timings = new List<DnsTiming> { new(null, await TimeCurrentDnsAsync(adapter, cancellation).ConfigureAwait(false)) };
        var current = CurrentDns(adapter);
        foreach (var provider in DnsProvider.Known)
        {
            // Já é o que está em uso: medir de novo daria dois números para o mesmo serviço.
            timings.Add(DnsProvider.ByAddress(current?.ToString()) == provider
                ? new DnsTiming(provider, timings[0].Milliseconds)
                : new DnsTiming(provider, await TimeDnsAsync(IPAddress.Parse(provider.IPv4[0]), cancellation).ConfigureAwait(false)));
        }

        return timings;
    }

    private static IPAddress? CurrentDns(AdapterInfo? adapter) =>
        adapter?.Dns.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? adapter?.Dns.FirstOrDefault(a => !a.IsIPv6SiteLocal);

    private static Task<double?> TimeCurrentDnsAsync(AdapterInfo? adapter, CancellationToken cancellation) =>
        CurrentDns(adapter) is { } server ? TimeDnsAsync(server, cancellation) : Task.FromResult<double?>(null);

    /// <summary>Tempo típico de um DNS: a primeira volta aquece a memória dele, as outras duas contam.</summary>
    private static async Task<double?> TimeDnsAsync(IPAddress server, CancellationToken cancellation)
    {
        var samples = new List<double?>();
        for (var round = 0; round < 3; round++)
        {
            var times = await Task.WhenAll(s_sites.Select(site => AskDnsAsync(server, site, cancellation))).ConfigureAwait(false);
            if (round > 0)
            {
                samples.AddRange(times);
            }
        }

        return DnsChoice.Typical(samples);
    }

    private static async Task<double?> AskDnsAsync(IPAddress server, string site, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(DnsTimeout);
        try
        {
            using var socket = new Socket(server.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            await socket.ConnectAsync(new IPEndPoint(server, 53), timeout.Token).ConfigureAwait(false);
            var id = (ushort)Random.Shared.Next(1, ushort.MaxValue);
            var reply = new byte[1500];
            var clock = Stopwatch.StartNew();
            await socket.SendAsync(DnsMessage.BuildQuery(id, site), timeout.Token).ConfigureAwait(false);
            while (true)
            {
                var length = await socket.ReceiveAsync(reply, timeout.Token).ConfigureAwait(false);
                if (DnsMessage.IsAnswer(reply.AsSpan(0, length), id))
                {
                    return clock.Elapsed.TotalMilliseconds;
                }
            }
        }
        catch (OperationCanceledException)
        {
            cancellation.ThrowIfCancellationRequested();
            return null;
        }
        catch (SocketException)
        {
            return null;
        }
    }

    /// <summary>Uma pergunta a cada 125 ms durante o tempo pedido.</summary>
    private static async Task<PingStats> SeriesAsync(IPAddress? address, TimeSpan duration, CancellationToken cancellation)
    {
        if (address is null)
        {
            return PingStats.Empty;
        }

        var count = Math.Max(1, (int)(duration / s_interval));
        var results = new ConcurrentDictionary<int, double?>();
        var pending = new List<Task>(count);
        using var timer = new PeriodicTimer(s_interval);
        for (var i = 0; i < count; i++)
        {
            var index = i;
            pending.Add(Task.Run(async () => results[index] = await PingAsync(address).ConfigureAwait(false), CancellationToken.None));
            await timer.WaitForNextTickAsync(cancellation).ConfigureAwait(false);
        }

        await Task.WhenAll(pending).ConfigureAwait(false);
        return PingStats.From(results.OrderBy(r => r.Key).Select(r => r.Value));
    }

    private static async Task<double?> PingAsync(IPAddress address)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(address, PingTimeout).ConfigureAwait(false);
            return reply.Status == IPStatus.Success ? reply.RoundtripTime : null;
        }
        catch (Exception error) when (error is PingException or InvalidOperationException or SocketException)
        {
            return null;
        }
    }

    /// <summary>
    /// O primeiro equipamento depois do roteador que responde. Pula os de endereço de casa
    /// (segundo roteador, repetidor), que não são da operadora.
    /// </summary>
    private static async Task<IPAddress?> FindOperatorAsync(IPAddress target, IPAddress? gateway, CancellationToken cancellation)
    {
        for (var hop = 2; hop <= 6; hop++)
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(target, 700, new byte[32], new PingOptions(hop, dontFragment: true)).ConfigureAwait(false);
                if (reply.Status == IPStatus.Success)
                {
                    return null;
                }

                if (reply.Status == IPStatus.TtlExpired && !IsHome(reply.Address) && !reply.Address.Equals(gateway)
                    && await PingAsync(reply.Address).ConfigureAwait(false) is not null)
                {
                    return reply.Address;
                }
            }
            catch (Exception error) when (error is PingException or InvalidOperationException or SocketException)
            {
                return null;
            }
        }

        return null;
    }

    private static bool IsHome(IPAddress address) => address.GetAddressBytes() is [192, 168, _, _];

    /// <summary>Algumas redes bloqueiam ping mas têm internet: tenta abrir uma conexão de verdade.</summary>
    private static async Task<bool> CanConnectAsync(CancellationToken cancellation)
    {
        foreach (var target in s_targets)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(1500);
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                await socket.ConnectAsync(new IPEndPoint(target, 443), timeout.Token).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException)
            {
                cancellation.ThrowIfCancellationRequested();
            }
            catch (SocketException)
            {
                // Tenta o próximo.
            }
        }

        return false;
    }

    /// <summary>Esquece os endereços de sites guardados pelo Windows.</summary>
    internal static void FlushDns()
    {
        try
        {
            _ = DnsFlushResolverCache();
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            // Windows sem essa função: os endereços vencem sozinhos.
        }
    }

    [LibraryImport("dnsapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int DnsFlushResolverCache();
}
