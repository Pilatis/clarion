using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Clarion.Core.Network;

namespace Clarion.App.Services.Connection;

/// <summary>O adaptador que está levando a internet deste PC.</summary>
/// <param name="Id">Identificador que não muda ("{...}").</param>
/// <param name="Name">Nome para o Windows ("Wi-Fi").</param>
/// <param name="IsWifi">Wi-Fi ou cabo.</param>
/// <param name="Index">Número do adaptador no IPv4.</param>
/// <param name="IndexV6">Número no IPv6, se estiver ligado.</param>
/// <param name="Gateway">Endereço do roteador.</param>
/// <param name="Dns">DNS em uso.</param>
/// <param name="HasVpn">Há uma VPN ligada por cima.</param>
public sealed record AdapterInfo(
    string Id, string Name, bool IsWifi, int Index, int? IndexV6, IPAddress? Gateway, IReadOnlyList<IPAddress> Dns, bool HasVpn)
{
    private static readonly string[] s_vpnWords = ["vpn", "wireguard", "wintun", "tap-windows", "tap-", "openvpn", "tailscale", "zerotier", "warp", "fortinet", "anyconnect"];

    /// <summary>Acha o adaptador físico com roteador. Nulo se o PC está sem rede.</summary>
    public static AdapterInfo? Find()
    {
        try
        {
            var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up).ToList();
            var vpn = up.Any(IsVpn);
            return up
                .Where(n => !IsVpn(n) && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .Select(n => Read(n, vpn))
                .OfType<AdapterInfo>()
                .Where(a => a.Gateway is not null)
                // Com cabo e Wi-Fi juntos, o Windows prefere o cabo.
                .OrderBy(a => a.IsWifi)
                .FirstOrDefault();
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    /// <summary>Procura um adaptador ligado pelo identificador.</summary>
    public static AdapterInfo? ById(string? id)
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => string.Equals(n.Id, id, StringComparison.OrdinalIgnoreCase))
                .Select(n => Read(n, vpn: false))
                .FirstOrDefault();
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Total de bytes que já passaram pelo adaptador: o mesmo contador que o Windows mostra em
    /// "Status" da conexão. A hora é a da leitura, para a velocidade não errar se a tela atrasar.
    /// </summary>
    public AdapterBytes? ReadBytes()
    {
        try
        {
            var stats = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.Id == Id)?.GetIPStatistics();
            return stats is null ? null : new AdapterBytes(Id, stats.BytesReceived, stats.BytesSent, Stopwatch.GetElapsedTime(0));
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    private static AdapterInfo? Read(NetworkInterface adapter, bool vpn)
    {
        try
        {
            var ip = adapter.GetIPProperties();
            var v4 = Try(() => ip.GetIPv4Properties()?.Index);
            if (v4 is not { } index)
            {
                return null;
            }

            var gateways = ip.GatewayAddresses.Select(g => g.Address).Where(a => !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.IPv6Any)).ToList();
            return new AdapterInfo(
                adapter.Id,
                adapter.Name,
                adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211,
                index,
                Try(() => ip.GetIPv6Properties()?.Index),
                gateways.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? gateways.FirstOrDefault(),
                [.. ip.DnsAddresses],
                vpn);
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    private static int? Try(Func<int?> read)
    {
        try
        {
            return read();
        }
        catch (NetworkInformationException)
        {
            // Este protocolo está desligado no adaptador.
            return null;
        }
    }

    private static bool IsVpn(NetworkInterface adapter) =>
        adapter.NetworkInterfaceType == NetworkInterfaceType.Ppp
        || s_vpnWords.Any(w => adapter.Description.Contains(w, StringComparison.OrdinalIgnoreCase) || adapter.Name.Contains(w, StringComparison.OrdinalIgnoreCase));
}
