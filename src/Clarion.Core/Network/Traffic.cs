using System.Net;
using System.Net.Sockets;

namespace Clarion.Core.Network;

/// <summary>O contador de bytes do adaptador, lido num instante.</summary>
/// <param name="AdapterId">Adaptador.</param>
/// <param name="Down">Total recebido desde que o adaptador ligou.</param>
/// <param name="Up">Total enviado.</param>
/// <param name="At">Quando foi lido, num relógio que não anda para trás.</param>
public sealed record AdapterBytes(string AdapterId, long Down, long Up, TimeSpan At)
{
    /// <summary>O que passou entre duas leituras. Nulo se trocou de adaptador ou se o contador recomeçou.</summary>
    public AdapterTraffic? Since(AdapterBytes? older) =>
        older is not null && older.AdapterId == AdapterId && Down >= older.Down && Up >= older.Up && At > older.At
            ? new AdapterTraffic(Down - older.Down, Up - older.Up, At - older.At)
            : null;
}

/// <summary>Bytes que passaram pelo adaptador num intervalo.</summary>
public sealed record AdapterTraffic(long DownBytes, long UpBytes, TimeSpan Elapsed)
{
    public double DownBitsPerSecond => DownBytes * 8 / Elapsed.TotalSeconds;

    public double UpBitsPerSecond => UpBytes * 8 / Elapsed.TotalSeconds;
}

/// <summary>Quanto um app usa a internet.</summary>
/// <param name="Name">Nome do processo, ou <see cref="TrafficMeter.Closed"/>.</param>
/// <param name="Paths">Programas com esse nome.</param>
/// <param name="DownBitsPerSecond">Velocidade agora: média de <see cref="TrafficMeter.SpeedSeconds"/> segundos.</param>
/// <param name="UpBitsPerSecond">O mesmo, enviando.</param>
/// <param name="DownBytes">Total baixado desde que a contagem começou.</param>
/// <param name="UpBytes">Total enviado desde que a contagem começou.</param>
public sealed record AppTraffic(string Name, IReadOnlyList<string> Paths, double DownBitsPerSecond, double UpBitsPerSecond, long DownBytes, long UpBytes);

/// <summary>
/// Soma os bytes que passam por processo, segundo a segundo. Recebe milhares de avisos por segundo
/// do Windows, então só soma; quem lê faz a conta. Nada é suavizado nem descartado: o total dos
/// apps é sempre a soma do que o Windows avisou.
/// </summary>
/// <param name="start">Segundo em que a contagem começou.</param>
public sealed class TrafficMeter(long start)
{
    /// <summary>A velocidade é a média de tantos segundos completos.</summary>
    public const int SpeedSeconds = 3;

    /// <summary>Nome dado ao que foi usado por programas que fecharam antes de dar para saber quem eram.</summary>
    public const string Closed = "";

    /// <summary>Quem mais usou neste período aparece primeiro.</summary>
    private const int RecentSeconds = 60;

    /// <summary>Os avisos chegam até 1 segundo depois: o segundo atual e o anterior ainda estão incompletos.</summary>
    private const int LateSeconds = 2;

    private readonly Lock _gate = new();
    private readonly Dictionary<(int Process, long Second), (long Down, long Up)> _pending = [];
    private readonly Dictionary<string, App> _apps = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="processId">Processo.</param>
    /// <param name="bytes">Tamanho.</param>
    /// <param name="received">Recebido ou enviado.</param>
    /// <param name="second">Segundo em que aconteceu.</param>
    public void Add(int processId, long bytes, bool received, long second)
    {
        lock (_gate)
        {
            var (down, up) = _pending.GetValueOrDefault((processId, second));
            _pending[(processId, second)] = received ? (down + bytes, up) : (down, up + bytes);
        }
    }

    /// <summary>Devolve cada app que usou a internet desde o começo, do que mais usou no último minuto para o que menos usou.</summary>
    public IReadOnlyList<AppTraffic> Read(long now, Func<int, (string Name, string? Path)?> describe)
    {
        ArgumentNullException.ThrowIfNull(describe);
        KeyValuePair<(int Process, long Second), (long Down, long Up)>[] taken;
        lock (_gate)
        {
            taken = [.. _pending];
            _pending.Clear();
        }

        foreach (var process in taken.GroupBy(p => p.Key.Process))
        {
            var (name, path) = describe(process.Key) ?? (Closed, null);
            if (!_apps.TryGetValue(name, out var app))
            {
                _apps[name] = app = new App();
            }

            if (path is not null)
            {
                app.Paths.Add(path);
            }

            foreach (var ((_, second), (down, up)) in process)
            {
                app.Down += down;
                app.Up += up;
                var (d, u) = app.Seconds.GetValueOrDefault(second);
                app.Seconds[second] = (d + down, u + up);
            }
        }

        var last = now - LateSeconds;
        var length = Math.Clamp(last - start, 1, SpeedSeconds);
        var result = new List<(AppTraffic App, long Recent)>(_apps.Count);
        foreach (var (name, app) in _apps)
        {
            foreach (var old in app.Seconds.Keys.Where(s => s <= now - RecentSeconds).ToList())
            {
                app.Seconds.Remove(old);
            }

            var window = app.Seconds.Where(s => s.Key > last - length && s.Key <= last).ToList();
            result.Add((
                new AppTraffic(name, [.. app.Paths], window.Sum(s => s.Value.Down) * 8.0 / length, window.Sum(s => s.Value.Up) * 8.0 / length, app.Down, app.Up),
                app.Seconds.Sum(s => s.Value.Down + s.Value.Up)));
        }

        return [.. result.OrderByDescending(r => r.Recent).ThenByDescending(r => r.App.DownBytes + r.App.UpBytes).Select(r => r.App)];
    }

    /// <summary>
    /// A conversa é com a internet: um dos lados é um endereço público e nenhum é da casa por outro
    /// caminho (grupo, aviso geral ou IPv6 da mesma rede, em que até o PC tem endereço público).
    /// </summary>
    public static bool IsInternet(IPAddress one, IPAddress other)
    {
        ArgumentNullException.ThrowIfNull(one);
        ArgumentNullException.ThrowIfNull(other);
        one = Plain(one);
        other = Plain(other);
        if (NeverInternet(one) || NeverInternet(other))
        {
            return false;
        }

        return one.AddressFamily == AddressFamily.InterNetworkV6 && other.AddressFamily == AddressFamily.InterNetworkV6
            ? IsPublic(one) && IsPublic(other) && !SameNetwork(one, other)
            : IsPublic(one) || IsPublic(other);
    }

    private static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    private static bool NeverInternet(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6Multicast || address.IsIPv6LinkLocal;
        }

        // De 224 em diante: grupos e avisos gerais (255.255.255.255).
        return address.GetAddressBytes()[0] >= 224;
    }

    private static bool IsPublic(IPAddress address)
    {
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return !address.IsIPv6UniqueLocal && !address.IsIPv6SiteLocal && !address.Equals(IPAddress.IPv6Any);
        }

        // 100.64 a 100.127 é de dentro da operadora ou de VPNs como a Tailscale.
        return address.GetAddressBytes() is not ([0 or 10 or 127 or >= 224, ..] or [192, 168, ..] or [172, >= 16 and <= 31, ..]
            or [169, 254, ..] or [100, >= 64 and <= 127, ..]);
    }

    private static bool SameNetwork(IPAddress one, IPAddress other) =>
        one.GetAddressBytes().AsSpan(0, 8).SequenceEqual(other.GetAddressBytes().AsSpan(0, 8));

    private sealed class App
    {
        public HashSet<string> Paths { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<long, (long Down, long Up)> Seconds { get; } = [];

        public long Down { get; set; }

        public long Up { get; set; }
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
