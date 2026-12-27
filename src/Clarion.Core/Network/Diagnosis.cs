namespace Clarion.Core.Network;

/// <summary>Como está um trecho do caminho até a internet.</summary>
public enum SegmentState
{
    NotMeasured,
    Measuring,
    Good,
    Unstable,
    Bad,
    NoReply,
}

/// <summary>Onde está o problema (ou se não há problema).</summary>
public enum Verdict
{
    /// <summary>Tudo respondeu bem.</summary>
    Great,

    /// <summary>O atraso já aparece entre o PC e o roteador.</summary>
    LocalNetwork,

    /// <summary>Até o roteador está bom; dali para fora, não.</summary>
    Operator,

    /// <summary>O roteador responde, mas a internet não.</summary>
    OperatorDown,

    /// <summary>Nem o roteador nem a internet respondem.</summary>
    RouterDown,

    /// <summary>O PC não está ligado a nenhuma rede.</summary>
    NoNetwork,

    /// <summary>Algo está ruim, mas o roteador (ou uma VPN) não respondeu para dizer onde.</summary>
    Inconclusive,
}

/// <summary>O que o teste mediu em cada ponto do caminho.</summary>
/// <param name="HasNetwork">Há um adaptador ligado a uma rede.</param>
/// <param name="IsWifi">A conexão é por Wi-Fi (senão, cabo).</param>
/// <param name="Router">Respostas do roteador.</param>
/// <param name="Operator">Respostas do primeiro ponto da operadora. Vazio se não deu para medir.</param>
/// <param name="Internet">Respostas de um servidor conhecido na internet.</param>
/// <param name="OnlineWithoutPing">A internet funciona, só que não responde ao tipo de pergunta do teste.</param>
public sealed record PathReading(
    bool HasNetwork, bool IsWifi, PingStats Router, PingStats Operator, PingStats Internet, bool OnlineWithoutPing = false);

/// <summary>O resultado do teste: a situação de cada trecho e a conclusão.</summary>
public sealed record Diagnosis(Verdict Verdict, SegmentState Router, SegmentState Operator, SegmentState Internet)
{
    private const double RouterGoodMs = 12;
    private const double RouterBadMs = 40;
    private const double InternetGoodMs = 70;
    private const double InternetBadMs = 130;

    public static Diagnosis From(PathReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        if (!reading.HasNetwork)
        {
            return new Diagnosis(Verdict.NoNetwork, SegmentState.NoReply, SegmentState.NotMeasured, SegmentState.NotMeasured);
        }

        var router = Rate(reading.Router, RouterGoodMs, RouterBadMs);
        var online = reading.Internet.HasReplies || reading.OnlineWithoutPing;
        if (!online)
        {
            return router == SegmentState.NoReply
                ? new Diagnosis(Verdict.RouterDown, SegmentState.NoReply, SegmentState.NotMeasured, SegmentState.NotMeasured)
                : new Diagnosis(Verdict.OperatorDown, router, SegmentState.NoReply, SegmentState.NoReply);
        }

        if (!reading.Internet.HasReplies)
        {
            return new Diagnosis(Verdict.Inconclusive, OrNotMeasured(router), SegmentState.NotMeasured, SegmentState.NotMeasured);
        }

        var total = Rate(reading.Internet, InternetGoodMs, InternetBadMs);
        if (router == SegmentState.NoReply)
        {
            // Muitos roteadores ignoram o teste. Se a internet está boa, o caminho até ele também está.
            return total == SegmentState.Good
                ? new Diagnosis(Verdict.Great, SegmentState.NotMeasured, SegmentState.NotMeasured, SegmentState.Good)
                : new Diagnosis(Verdict.Inconclusive, SegmentState.NotMeasured, SegmentState.NotMeasured, total);
        }

        // O que já vem ruim do roteador não é culpa de quem está depois dele.
        var beyond = Rate(Beyond(reading.Internet, reading.Router), InternetGoodMs, InternetBadMs);
        var first = reading.Operator.HasReplies
            ? Rate(Beyond(reading.Operator, reading.Router), InternetGoodMs, InternetBadMs)
            : SegmentState.NotMeasured;

        // Os equipamentos da operadora costumam responder devagar de propósito: se a internet,
        // que passa por eles, chega bem, o trecho está bom.
        if (first != SegmentState.NotMeasured && beyond == SegmentState.Good)
        {
            first = SegmentState.Good;
        }

        var verdict = router != SegmentState.Good ? Verdict.LocalNetwork
            : beyond != SegmentState.Good ? Verdict.Operator
            : Verdict.Great;
        return new Diagnosis(verdict, router, first, beyond);
    }

    /// <summary>Nota de uma série de respostas para os limites de um trecho.</summary>
    public static SegmentState Rate(PingStats stats, double goodMs, double badMs)
    {
        ArgumentNullException.ThrowIfNull(stats);
        if (!stats.HasReplies)
        {
            return SegmentState.NoReply;
        }

        // Uma resposta perdida sozinha acontece em qualquer Wi-Fi.
        var loss = stats.Lost <= 1 ? 0 : stats.LossPercent;
        if (stats.AverageMs > badMs || stats.JitterMs > 35 || loss > 5)
        {
            return SegmentState.Bad;
        }

        return stats.AverageMs > goodMs || stats.JitterMs > 12 || loss > 1 ? SegmentState.Unstable : SegmentState.Good;
    }

    private static SegmentState OrNotMeasured(SegmentState state) => state == SegmentState.NoReply ? SegmentState.NotMeasured : state;

    private static PingStats Beyond(PingStats far, PingStats near)
    {
        var loss = Math.Max(0, far.LossPercent - near.LossPercent);
        var lost = (int)Math.Round(loss * far.Sent / 100);
        return new PingStats(
            far.Sent,
            far.Sent - lost,
            Math.Max(0, far.AverageMs - near.AverageMs),
            Math.Max(0, far.JitterMs - near.JitterMs),
            far.MaximumMs);
    }
}
