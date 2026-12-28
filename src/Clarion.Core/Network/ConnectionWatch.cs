namespace Clarion.Core.Network;

/// <summary>Uma olhada rápida na conexão, feita de poucos em poucos segundos.</summary>
/// <param name="When">Quando.</param>
/// <param name="LinkUp">O PC está ligado a uma rede (Wi-Fi conectado ou cabo).</param>
/// <param name="IsWifi">A rede é Wi-Fi.</param>
/// <param name="RouterReplied">O roteador respondeu.</param>
/// <param name="Online">A internet respondeu.</param>
/// <param name="PingMs">Tempo de resposta da internet, se respondeu ao ping. Vem sempre do mesmo endereço, para os números serem comparáveis.</param>
/// <param name="Bytes">Contador do adaptador neste instante.</param>
/// <param name="Signal">Sinal do Wi-Fi, de 0 a 100.</param>
public sealed record ConnectionGlance(
    DateTimeOffset When, bool LinkUp, bool IsWifi, bool RouterReplied, bool Online, double? PingMs, AdapterBytes? Bytes = null, int? Signal = null);

/// <summary>
/// Acompanha a conexão e reconhece quedas. Uma olhada sem resposta não é queda: precisa de três
/// seguidas. Um buraco grande entre duas olhadas é o PC dormindo, e não conta.
/// </summary>
public sealed class ConnectionWatch
{
    public const int FailuresToDrop = 3;
    private static readonly TimeSpan s_sleepGap = TimeSpan.FromSeconds(40);

    private ConnectionGlance? _last;
    private bool _wasOnline;
    private bool _wasWifi;
    private bool _routerReplies;
    private int _failures;
    private DateTimeOffset _failingSince;
    private DropCause _cause;
    private double? _baseline;

    /// <summary>A internet está fora agora.</summary>
    public bool IsDown { get; private set; }

    /// <summary>Quando a queda atual começou.</summary>
    public DateTimeOffset DownSince => _failingSince;

    /// <summary>De quem parece ser a queda atual.</summary>
    public DropCause Cause => _cause;

    /// <summary>Ainda sem resposta: vale olhar de novo logo.</summary>
    public bool IsSuspicious => _failures > 0;

    /// <summary>O ping normal desta conexão com pouca coisa acontecendo.</summary>
    public double? BaselinePing => _baseline;

    /// <summary>Processa uma olhada. Devolve a queda quando ela termina.</summary>
    public ConnectionDrop? Add(ConnectionGlance glance)
    {
        ArgumentNullException.ThrowIfNull(glance);
        var slept = _last is not null && glance.When - _last.When > s_sleepGap;
        _last = glance;
        if (slept)
        {
            Reset();
        }

        if (glance.LinkUp)
        {
            _wasWifi = glance.IsWifi;
        }

        if (glance.RouterReplied)
        {
            _routerReplies = true;
        }

        if (glance.Online)
        {
            ConnectionDrop? ended = IsDown ? new ConnectionDrop(_failingSince, glance.When - _failingSince, _cause) : null;
            _failures = 0;
            IsDown = false;
            _wasOnline = true;
            if (glance.PingMs is { } ping)
            {
                // Desce rápido e sobe devagar: representa a conexão folgada, não a cheia.
                _baseline = _baseline is not { } b ? ping : b + ((ping - b) * (ping < b ? 0.2 : 0.01));
            }

            return ended;
        }

        // Só conta como queda se a internet chegou a funcionar antes.
        if (!_wasOnline)
        {
            return null;
        }

        if (_failures == 0)
        {
            _failingSince = glance.When;
            _cause = DropCause.Unknown;
        }

        _failures++;
        _cause = Worse(_cause, Blame(glance));
        IsDown = _failures >= FailuresToDrop;
        return null;
    }

    /// <summary>A resposta foi bem mais lenta que o normal.</summary>
    public bool IsSpike(double pingMs) => _baseline is { } b && pingMs > (b * 2) + 40;

    /// <summary>Esquece a situação atual (depois de dormir ou de o próprio Clarion mexer na rede).</summary>
    public void Reset()
    {
        _failures = 0;
        IsDown = false;
        _wasOnline = false;
    }

    private DropCause Blame(ConnectionGlance glance) =>
        !glance.LinkUp ? (_wasWifi ? DropCause.Wifi : DropCause.Unknown)
        : glance.RouterReplied ? DropCause.Operator
        : _routerReplies ? DropCause.Router
        : DropCause.Unknown;

    /// <summary>Vale o elo mais próximo do PC: sem Wi-Fi, o resto não tem como responder.</summary>
    private static DropCause Worse(DropCause a, DropCause b) => (a, b) switch
    {
        (DropCause.Wifi, _) or (_, DropCause.Wifi) => DropCause.Wifi,
        (DropCause.Router, _) or (_, DropCause.Router) => DropCause.Router,
        (DropCause.Operator, _) or (_, DropCause.Operator) => DropCause.Operator,
        _ => DropCause.Unknown,
    };
}
