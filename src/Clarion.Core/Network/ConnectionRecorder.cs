namespace Clarion.Core.Network;

/// <summary>Transforma as olhadas na conexão em medições para o histórico.</summary>
public sealed class ConnectionRecorder
{
    /// <summary>
    /// Tantas perguntas seguidas sem resposta, com a internet funcionando, não são perda: algo no
    /// caminho (VPN, rede de empresa) bloqueou o ping.
    /// </summary>
    public const int BlockedAfter = 10;

    /// <summary>Entre uma olhada e outra passam poucos segundos. Mais que isso, o Clarion não estava acompanhando.</summary>
    private static readonly TimeSpan s_followed = TimeSpan.FromSeconds(20);

    private ConnectionGlance? _previous;
    private double? _lastPing;
    private int _unanswered;
    private bool _answers;

    /// <summary>Processa uma olhada.</summary>
    /// <param name="glance">A olhada.</param>
    /// <param name="spike">A resposta foi bem mais lenta que o normal.</param>
    /// <param name="down">A internet está fora: o tempo conta como queda, e não como perda.</param>
    public ConnectionSample Add(ConnectionGlance glance, bool spike, bool down)
    {
        ArgumentNullException.ThrowIfNull(glance);
        var gap = _previous is null ? TimeSpan.Zero : glance.When - _previous.When;
        var followed = gap > TimeSpan.Zero && gap <= s_followed;
        var traffic = glance.Bytes?.Since(_previous?.Bytes);
        _previous = glance;
        if (!followed || down)
        {
            (_unanswered, _lastPing) = (0, null);
        }

        var lost = 0;
        double? change = null;
        if (glance.PingMs is { } ping)
        {
            // Só dá para saber que se perdeu quando a resposta volta: antes, pode ser uma queda.
            lost = _unanswered;
            change = _unanswered == 0 && _lastPing is { } last ? Math.Abs(ping - last) : null;
            (_unanswered, _lastPing, _answers) = (0, ping, true);
        }
        else if (_answers && !down && glance.LinkUp && ++_unanswered >= BlockedAfter)
        {
            (_unanswered, _lastPing, _answers) = (0, null, false);
        }

        return new ConnectionSample(glance.When, glance.PingMs)
        {
            Spike = spike,
            Lost = lost,
            ChangeMs = change,
            Covered = followed ? gap : TimeSpan.Zero,
            Traffic = traffic,
            Signal = glance.Signal,
        };
    }
}
