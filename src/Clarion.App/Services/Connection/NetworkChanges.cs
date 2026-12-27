using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using Clarion.Core.Network;
using Microsoft.Win32;

namespace Clarion.App.Services.Connection;

/// <summary>O que este PC permite ajustar e como está agora.</summary>
/// <param name="Band">Opção de preferir 5 GHz, se o adaptador tiver.</param>
/// <param name="PowerLevel">Economia de energia do Wi-Fi na tomada (0 = desempenho máximo); nulo se não existe.</param>
/// <param name="PluggedIn">O PC está na tomada.</param>
/// <param name="ManualDns">A pessoa já escolheu um DNS à mão.</param>
/// <param name="ManagedNetwork">Computador de empresa ou com VPN: o DNS não é para mexer.</param>
public sealed record NetworkOptions(BandPreference? Band, int? PowerLevel, bool PluggedIn, bool ManualDns, bool ManagedNetwork);

/// <summary>As mudanças que o Clarion faz na rede, e o caminho de volta de cada uma.</summary>
public interface INetworkChanges : IAdjustmentUndo
{
    Task<NetworkOptions> ReadOptionsAsync(AdapterInfo? adapter, CancellationToken cancellation);

    INetworkAdjustment PreferFiveGhz(AdapterInfo adapter, BandPreference band);

    INetworkAdjustment UseDns(AdapterInfo adapter, DnsProvider provider);

    INetworkAdjustment MaximumWifiPower();

    /// <summary>Limita a velocidade das atualizações do Windows.</summary>
    INetworkAdjustment LimitUpdates();

    /// <summary>Limpa os endereços guardados.</summary>
    void FlushDns();

    /// <summary>Pede um endereço novo ao roteador.</summary>
    Task RenewAddressAsync(AdapterInfo adapter, CancellationToken cancellation);

    /// <summary>Desliga e liga o adaptador.</summary>
    Task<bool> RestartAdapterAsync(string adapterId, CancellationToken cancellation);

    /// <summary>Refaz a rede do Windows. Só vale depois de reiniciar o PC.</summary>
    Task<bool> ResetNetworkAsync(CancellationToken cancellation);
}

/// <inheritdoc cref="INetworkChanges"/>
public sealed partial class NetworkChanges : INetworkChanges
{
    /// <summary>Quanto da internet as atualizações podem usar com o limite ligado.</summary>
    private const int UpdatePercent = 10;

    public async Task<NetworkOptions> ReadOptionsAsync(AdapterInfo? adapter, CancellationToken cancellation)
    {
        var wifi = adapter?.IsWifi == true;
        var band = wifi ? BandPreference.Find(await ReadPropertiesAsync(adapter!.Id, cancellation).ConfigureAwait(false)) : null;
        return new NetworkOptions(
            band,
            wifi ? (int?)PowerSetting.Read()?.Level : null,
            System.Windows.SystemParameters.PowerLineStatus == System.Windows.PowerLineStatus.Online,
            adapter is not null && ReadDns(adapter.Id) is { IsManual: true },
            adapter?.HasVpn == true || await Task.Run(IsCompanyPc, cancellation).ConfigureAwait(false));
    }

    public INetworkAdjustment PreferFiveGhz(AdapterInfo adapter, BandPreference band)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(band);
        return new Adjustment(
            AdjustmentKind.PreferFiveGhz, adapter.Id, null, AdjustmentGoal.Ping,
            async token => BandPreference.Find(await ReadPropertiesAsync(adapter.Id, token).ConfigureAwait(false)) is { } now
                ? JsonSerializer.Serialize(new BandState(now.Keyword, now.CurrentValue))
                : null,
            token => SetPropertyAsync(adapter.Id, new BandState(band.Keyword, band.FiveGhzValue), token));
    }

    public INetworkAdjustment UseDns(AdapterInfo adapter, DnsProvider provider)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(provider);
        var six = adapter.IndexV6 is not null && adapter.Dns.Any(a => a.AddressFamily == AddressFamily.InterNetworkV6 && !a.IsIPv6SiteLocal);
        return new Adjustment(
            AdjustmentKind.FastDns, adapter.Id, provider.Key, AdjustmentGoal.Dns,
            _ => Task.FromResult(ReadDns(adapter.Id) is { } now ? JsonSerializer.Serialize(now) : null),
            token => WriteDnsAsync(
                adapter.Id,
                new DnsState(string.Join(',', provider.IPv4), six ? string.Join(',', provider.IPv6) : null),
                token));
    }

    public INetworkAdjustment MaximumWifiPower() => new Adjustment(
        AdjustmentKind.WifiPower, null, null, AdjustmentGoal.Ping,
        _ => Task.FromResult(PowerSetting.Read() is { } now ? string.Create(CultureInfo.InvariantCulture, $"{now.Plan}|{now.Level}") : null),
        _ => Task.FromResult(PowerSetting.Read() is { } now && PowerSetting.Write(now.Plan, 0)));

    public INetworkAdjustment LimitUpdates() => new Adjustment(
        AdjustmentKind.LimitUpdates, null, null, AdjustmentGoal.Ping,
        async token =>
        {
            var (ok, output) = await SystemCommand.PowerShellAsync(
                "'{0}|{1}' -f [int](Get-DOPercentageMaxBackgroundBandwidth), [int](Get-DOPercentageMaxForegroundBandwidth)", token).ConfigureAwait(false);
            return ok && ParsePair(output) is not null ? output.Trim() : null;
        },
        token => SetUpdateLimitAsync(UpdatePercent, UpdatePercent, token));

    public async Task<bool> UndoAsync(AdjustmentRecord record, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.Previous is not { } previous)
        {
            return true;
        }

        try
        {
            switch (record.Kind)
            {
                case AdjustmentKind.PreferFiveGhz:
                    return JsonSerializer.Deserialize<BandState>(previous) is { } band
                        && record.AdapterId is { } adapter
                        && await SetPropertyAsync(adapter, band, cancellation).ConfigureAwait(false);
                case AdjustmentKind.FastDns:
                    return JsonSerializer.Deserialize<DnsState>(previous) is { } dns
                        && record.AdapterId is { } id
                        && await WriteDnsAsync(id, dns, cancellation).ConfigureAwait(false);
                case AdjustmentKind.WifiPower:
                    return previous.Split('|') is [var plan, var level]
                        && Guid.TryParse(plan, out var guid)
                        && uint.TryParse(level, CultureInfo.InvariantCulture, out var value)
                        && PowerSetting.Write(guid, value);
                case AdjustmentKind.LimitUpdates:
                    return ParsePair(previous) is { } limit && await SetUpdateLimitAsync(limit.Background, limit.Foreground, cancellation).ConfigureAwait(false);
                default:
                    return true;
            }
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public void FlushDns() => ConnectionProbe.FlushDns();

    public async Task RenewAddressAsync(AdapterInfo adapter, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        await SystemCommand.RunAsync("ipconfig.exe", ["/release", adapter.Name], TimeSpan.FromSeconds(15), cancellation).ConfigureAwait(false);

        // Sem o "renew" o PC ficaria sem endereço: este passo não é interrompido.
        await SystemCommand.RunAsync("ipconfig.exe", ["/renew", adapter.Name], TimeSpan.FromSeconds(40), CancellationToken.None).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
    }

    public async Task<bool> RestartAdapterAsync(string adapterId, CancellationToken cancellation) =>
        (await SystemCommand.PowerShellAsync($"{FindAdapter(adapterId)}; $a | Restart-NetAdapter -Confirm:$false", CancellationToken.None).ConfigureAwait(false)).Ok;

    public async Task<bool> ResetNetworkAsync(CancellationToken cancellation)
    {
        var sockets = await SystemCommand.NetshAsync("winsock reset", cancellation).ConfigureAwait(false);

        // O "int ip reset" devolve erro quando uma chave protegida não deixa, mesmo tendo feito o resto.
        await SystemCommand.NetshAsync("int ip reset", cancellation).ConfigureAwait(false);
        return sockets;
    }

    private static string FindAdapter(string adapterId) =>
        $"$a = Get-NetAdapter | Where-Object InterfaceGuid -eq {SystemCommand.Quote(adapterId)}; if (-not $a) {{ exit 1 }}";

    private static async Task<IReadOnlyList<AdapterProperty>> ReadPropertiesAsync(string adapterId, CancellationToken cancellation)
    {
        var (ok, output) = await SystemCommand.PowerShellAsync(
            FindAdapter(adapterId)
            + "; $p = @($a | Get-NetAdapterAdvancedProperty | ForEach-Object { [pscustomobject]@{ Keyword=[string]$_.RegistryKeyword; DisplayName=[string]$_.DisplayName;"
            + " CurrentValue=[string](@($_.RegistryValue)[0]); ValidValues=@($_.ValidRegistryValues | ForEach-Object { [string]$_ }); ValidNames=@($_.ValidDisplayValues | ForEach-Object { [string]$_ }) } });"
            + " ConvertTo-Json -InputObject $p -Depth 4 -Compress",
            cancellation).ConfigureAwait(false);
        if (!ok)
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<AdapterProperty>>(output) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static async Task<bool> SetPropertyAsync(string adapterId, BandState state, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();

        // Troca a opção e o Windows reinicia o adaptador; interromper no meio seria pior que esperar.
        return (await SystemCommand.PowerShellAsync(
            $"{FindAdapter(adapterId)}; $a | Set-NetAdapterAdvancedProperty -RegistryKeyword {SystemCommand.Quote(state.Keyword)} -RegistryValue {SystemCommand.Quote(state.Value)}",
            CancellationToken.None).ConfigureAwait(false)).Ok;
    }

    private static DnsState? ReadDns(string adapterId)
    {
        try
        {
            using var four = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{adapterId}");
            using var six = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\{adapterId}");
            return four is null
                ? null
                : new DnsState(
                    four.GetValue("NameServer") as string ?? string.Empty,
                    six?.GetValue("NameServer") as string ?? string.Empty,
                    four.GetValue("ProfileNameServer") is string { Length: > 0 });
        }
        catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>Coloca os DNS da lista, ou volta para o automático quando ela está vazia. Nulo não mexe.</summary>
    private static async Task<bool> WriteDnsAsync(string adapterId, DnsState state, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (AdapterInfo.ById(adapterId) is not { } adapter)
        {
            return false;
        }

        var ok = await WriteFamilyAsync("ipv4", adapter.Index, state.V4).ConfigureAwait(false);
        if (adapter.IndexV6 is { } six)
        {
            ok &= await WriteFamilyAsync("ipv6", six, state.V6).ConfigureAwait(false);
        }

        ConnectionProbe.FlushDns();
        return ok;
    }

    private static async Task<bool> WriteFamilyAsync(string family, int index, string? servers)
    {
        if (servers is null)
        {
            return true;
        }

        // Só endereços de verdade chegam à linha de comando.
        var list = servers.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => IPAddress.TryParse(s, out var ip) ? ip : null).OfType<IPAddress>().ToList();
        var name = index.ToString(CultureInfo.InvariantCulture);
        if (list.Count == 0)
        {
            return await SystemCommand.NetshAsync($"interface {family} set dnsservers name={name} source=dhcp").ConfigureAwait(false);
        }

        var ok = await SystemCommand.NetshAsync($"interface {family} set dnsservers name={name} source=static address={list[0]} validate=no").ConfigureAwait(false);
        for (var i = 1; i < list.Count && ok; i++)
        {
            ok = await SystemCommand.NetshAsync($"interface {family} add dnsservers name={name} address={list[i]} index={i + 1} validate=no").ConfigureAwait(false);
        }

        return ok;
    }

    private static async Task<bool> SetUpdateLimitAsync(int background, int foreground, CancellationToken cancellation)
    {
        // 45 e 90 são os padrões do Windows: nesse caso, melhor tirar o limite do que fixar o número.
        static string Part(string name, int value, int standard) => value == standard || value is < 1 or > 100
            ? $"Set-DOPercentageMax{name}Bandwidth -Reset"
            : string.Create(CultureInfo.InvariantCulture, $"Set-DOPercentageMax{name}Bandwidth -Max{name}BandwidthPercentage {value}");

        cancellation.ThrowIfCancellationRequested();
        return (await SystemCommand.PowerShellAsync($"{Part("Background", background, 45)}; {Part("Foreground", foreground, 90)}", CancellationToken.None).ConfigureAwait(false)).Ok;
    }

    private static (int Background, int Foreground)? ParsePair(string text) =>
        text.Trim().Split('|') is [var a, var b]
        && int.TryParse(a, CultureInfo.InvariantCulture, out var background)
        && int.TryParse(b, CultureInfo.InvariantCulture, out var foreground)
            ? (background, foreground)
            : null;

    /// <summary>PC que faz parte de um domínio: a rede é cuidada pela empresa ou escola.</summary>
    private static bool IsCompanyPc()
    {
        const int joinedDomain = 3;
        var name = nint.Zero;
        try
        {
            return NetGetJoinInformation(null, out name, out var status) == 0 && status == joinedDomain;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
        finally
        {
            if (name != nint.Zero)
            {
                _ = NetApiBufferFree(name);
            }
        }
    }

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int NetGetJoinInformation(string? server, out nint name, out int status);

    [LibraryImport("netapi32.dll")]
    private static partial int NetApiBufferFree(nint buffer);

    private sealed record BandState(string Keyword, string Value);

    /// <summary>DNS escolhidos à mão. Vazio = automático; nulo = não mexer nesse protocolo.</summary>
    private sealed record DnsState(string? V4, string? V6, bool FromProfile = false)
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsManual => FromProfile || !string.IsNullOrWhiteSpace(V4) || !string.IsNullOrWhiteSpace(V6);
    }

    private sealed class Adjustment(
        AdjustmentKind kind, string? adapterId, string? target, AdjustmentGoal goal,
        Func<CancellationToken, Task<string?>> read, Func<CancellationToken, Task<bool>> apply) : INetworkAdjustment
    {
        public AdjustmentKind Kind => kind;

        public string? AdapterId => adapterId;

        public string? Target => target;

        public AdjustmentGoal Goal => goal;

        public Task<string?> ReadAsync(CancellationToken cancellation) => read(cancellation);

        public Task<bool> ApplyAsync(CancellationToken cancellation) => apply(cancellation);
    }
}
