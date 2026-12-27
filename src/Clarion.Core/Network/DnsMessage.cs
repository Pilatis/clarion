using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace Clarion.Core.Network;

/// <summary>Monta e confere uma pergunta de DNS ("qual é o endereço deste site?"), para medir o tempo de resposta.</summary>
public static class DnsMessage
{
    private const int HeaderLength = 12;

    /// <summary>Uma pergunta pelo endereço IPv4 de um site.</summary>
    public static byte[] BuildQuery(ushort id, string host)
    {
        ArgumentException.ThrowIfNullOrEmpty(host);
        var labels = host.TrimEnd('.').Split('.');
        if (labels.Any(l => l.Length is 0 or > 63))
        {
            throw new ArgumentException("Nome de site inválido.", nameof(host));
        }

        var buffer = new byte[HeaderLength + labels.Sum(l => l.Length + 1) + 1 + 4];
        BinaryPrimitives.WriteUInt16BigEndian(buffer, id);
        buffer[2] = 0x01; // pede para o servidor procurar a resposta
        buffer[5] = 0x01; // uma pergunta
        var at = HeaderLength;
        foreach (var label in labels)
        {
            buffer[at++] = (byte)label.Length;
            at += Encoding.ASCII.GetBytes(label, buffer.AsSpan(at));
        }

        buffer[at + 2] = 0x01; // tipo A
        buffer[at + 4] = 0x01; // classe internet
        return buffer;
    }

    /// <summary>A resposta é da nossa pergunta e trouxe pelo menos um endereço.</summary>
    public static bool IsAnswer(ReadOnlySpan<byte> reply, ushort id) =>
        reply.Length >= HeaderLength
        && BinaryPrimitives.ReadUInt16BigEndian(reply) == id
        && (reply[2] & 0x80) != 0
        && (reply[3] & 0x0F) == 0
        && BinaryPrimitives.ReadUInt16BigEndian(reply[6..]) > 0;
}

/// <summary>Um serviço de DNS conhecido.</summary>
/// <param name="Key">Identificador salvo nas preferências.</param>
/// <param name="Name">Nome para a pessoa.</param>
/// <param name="IPv4">Endereços IPv4, principal e reserva.</param>
/// <param name="IPv6">Endereços IPv6, principal e reserva.</param>
/// <param name="Note">Observação curta.</param>
public sealed record DnsProvider(string Key, string Name, IReadOnlyList<string> IPv4, IReadOnlyList<string> IPv6, string? Note = null)
{
    public static IReadOnlyList<DnsProvider> Known { get; } =
    [
        new("cloudflare", "Cloudflare", ["1.1.1.1", "1.0.0.1"], ["2606:4700:4700::1111", "2606:4700:4700::1001"]),
        new("google", "Google", ["8.8.8.8", "8.8.4.4"], ["2001:4860:4860::8888", "2001:4860:4860::8844"]),
        new("quad9", "Quad9", ["9.9.9.9", "149.112.112.112"], ["2620:fe::fe", "2620:fe::9"], "bloqueia sites perigosos"),
    ];

    public static DnsProvider? Find(string? key) => Known.FirstOrDefault(p => p.Key == key);

    /// <summary>O serviço conhecido que usa este endereço, se houver.</summary>
    public static DnsProvider? ByAddress(string? address) =>
        IPAddress.TryParse(address, out var ip)
            ? Known.FirstOrDefault(p => p.IPv4.Concat(p.IPv6).Any(a => IPAddress.Parse(a).Equals(ip)))
            : null;
}

/// <summary>Quanto um DNS demorou.</summary>
/// <param name="Provider">O serviço conhecido; nulo para o DNS que já está em uso.</param>
/// <param name="Milliseconds">Tempo típico; nulo se não respondeu direito.</param>
public sealed record DnsTiming(DnsProvider? Provider, double? Milliseconds);

/// <summary>Compara os tempos de DNS e diz se vale a pena trocar.</summary>
public static class DnsChoice
{
    /// <summary>Tempo típico: o do meio, para uma resposta lenta isolada não pesar. Exige a maioria das respostas.</summary>
    public static double? Typical(IReadOnlyList<double?> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var ok = samples.OfType<double>().Order().ToList();
        return ok.Count == 0 || ok.Count * 2 < samples.Count ? null : ok[ok.Count / 2];
    }

    /// <summary>O DNS que vale a troca, ou nulo se o atual já está bom.</summary>
    public static DnsTiming? Better(IReadOnlyList<DnsTiming> timings)
    {
        ArgumentNullException.ThrowIfNull(timings);
        var best = timings.Where(t => t.Provider is not null && t.Milliseconds is not null).MinBy(t => t.Milliseconds);
        if (best is null)
        {
            return null;
        }

        var current = timings.FirstOrDefault(t => t.Provider is null);
        if (current is null)
        {
            return null;
        }

        // Diferença pequena não se percebe e não compensa mexer.
        return current.Milliseconds is not { } now || (now - best.Milliseconds >= 8 && best.Milliseconds <= now * 0.8) ? best : null;
    }
}
