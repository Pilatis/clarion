using System.Net;

namespace Clarion.Core.Network;

/// <summary>Quanto um app baixa e envia agora, em bits por segundo.</summary>
public sealed record AppTraffic(string Name, IReadOnlyList<string> Paths, double DownBitsPerSecond, double UpBitsPerSecond);

/// <summary>
/// Soma os bytes que passam por processo e devolve a velocidade por app. Recebe milhares de
/// avisos por segundo do Windows, então só soma; quem lê faz a conta.
/// </summary>
public sealed class TrafficMeter
{
    private readonly Lock _gate = new();
    private readonly Dictionary<int, (long Down, long Up)> _bytes = [];
    private readonly Dictionary<string, (double Down, double Up, IReadOnlyList<string> Paths, int Quiet)> _rates = new(StringComparer.OrdinalIgnoreCase);

    public void Add(int processId, long bytes, bool received)
    {
        lock (_gate)
        {
            var (down, up) = _bytes.GetValueOrDefault(processId);
            _bytes[processId] = received ? (down + bytes, up) : (down, up + bytes);
        }
    }

    /// <summary>
    /// Fecha o período e devolve a velocidade de cada app, do que mais usa para o que menos usa.
    /// A velocidade é suavizada para os números não ficarem pulando; quem para some em alguns segundos.
    /// </summary>
    public IReadOnlyList<AppTraffic> Read(TimeSpan elapsed, Func<int, (string Name, string? Path)?> describe)
    {
        ArgumentNullException.ThrowIfNull(describe);
        KeyValuePair<int, (long Down, long Up)>[] taken;
        lock (_gate)
        {
            taken = [.. _bytes];
            _bytes.Clear();
        }

        var seconds = Math.Max(0.1, elapsed.TotalSeconds);
        var now = taken
            .Select(p => (Info: describe(p.Key), p.Value))
            .Where(p => p.Info is not null)
            .GroupBy(p => p.Info!.Value.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => (Down: g.Sum(p => p.Value.Down) * 8 / seconds, Up: g.Sum(p => p.Value.Up) * 8 / seconds,
                    Paths: (IReadOnlyList<string>)[.. g.Select(p => p.Info!.Value.Path).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)]),
                StringComparer.OrdinalIgnoreCase);

        foreach (var name in _rates.Keys.Union(now.Keys, StringComparer.OrdinalIgnoreCase).ToList())
        {
            var old = _rates.GetValueOrDefault(name);
            if (now.TryGetValue(name, out var fresh))
            {
                var paths = old.Paths is null ? fresh.Paths : [.. old.Paths.Union(fresh.Paths, StringComparer.OrdinalIgnoreCase)];
                _rates[name] = (Blend(old.Down, fresh.Down), Blend(old.Up, fresh.Up), paths, 0);
            }
            else if (old.Quiet >= 8)
            {
                _rates.Remove(name);
            }
            else
            {
                _rates[name] = (Blend(old.Down, 0), Blend(old.Up, 0), old.Paths ?? [], old.Quiet + 1);
            }
        }

        return [.. _rates
            .Select(r => new AppTraffic(r.Key, r.Value.Paths, r.Value.Down, r.Value.Up))
            .OrderByDescending(a => a.DownBitsPerSecond + a.UpBitsPerSecond)];
    }

    private static double Blend(double old, double now) => (old * 0.4) + (now * 0.6) is var v and >= 1 ? v : 0;

    /// <summary>
    /// O endereço é da internet. Conversa dentro do PC ou com aparelhos da casa não gasta a conexão.
    /// </summary>
    public static bool IsInternet(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal || address.IsIPv6Multicast || address.IsIPv6UniqueLocal)
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            return !address.Equals(IPAddress.IPv6Any);
        }

        Span<byte> b = stackalloc byte[4];
        address.TryWriteBytes(b, out _);
        return !(b[0] is 0 or 10 or 127 or >= 224
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 172 && b[1] is >= 16 and <= 31)
            || (b[0] == 169 && b[1] == 254));
    }
}

/// <summary>Percebe quando a própria pessoa encheu a internet e o ping subiu por isso.</summary>
public static class LineCongestion
{
    /// <summary>O ping subiu muito enquanto passa bastante coisa pela conexão.</summary>
    public static bool IsFull(double? idlePing, double? pingNow, double bitsPerSecond) =>
        idlePing is { } idle && pingNow is { } now && bitsPerSecond >= 3_000_000 && now >= (idle * 2) + 20;
}

/// <summary>Reconhece jogos pelo lugar onde estão instalados.</summary>
public static class GameDetector
{
    private static readonly string[] s_folders =
    [
        @"\steamapps\common\", @"\Epic Games\", @"\Riot Games\", @"\XboxGames\", @"\GOG Galaxy\Games\", @"\GOG Games\",
        @"\EA Games\", @"\Origin Games\", @"\Ubisoft Game Launcher\games\", @"\Battle.net\Games\", @"\Rockstar Games\",
        @"\Roblox\Versions\", @"\.minecraft\", @"\Garena\",
    ];

    /// <summary>Lojas, iniciadores e ajudantes que moram nas pastas dos jogos mas não são o jogo.</summary>
    private static readonly string[] s_notGames =
    [
        "launcher", "crashhandler", "crashreport", "crashpad", "riotclient", "webhelper", "updater", "installer", "setup",
        "vgtray", "redist", "easyanticheat", "beservice", "wallpaper",
    ];

    public static bool IsGame(string? path)
    {
        if (string.IsNullOrEmpty(path) || !s_folders.Any(f => path.Contains(f, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        // A pasta também conta: o Wallpaper Engine vive em steamapps\common.
        var name = path[(path.LastIndexOf('\\') + 1)..];
        return !s_notGames.Any(n => name.Contains(n, StringComparison.OrdinalIgnoreCase)
            || path.Contains($@"\{n}", StringComparison.OrdinalIgnoreCase));
    }
}
