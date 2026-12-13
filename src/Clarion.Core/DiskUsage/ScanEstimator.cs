namespace Clarion.Core.DiskUsage;

/// <summary>Quanto da leitura já foi feito e quanto tempo falta, quando dá para saber.</summary>
/// <param name="Fraction">De 0 a 1, ou nulo quando o tamanho total é desconhecido.</param>
/// <param name="Remaining">Tempo restante estimado, ou nulo enquanto ainda não há dados suficientes.</param>
public sealed record ScanEstimate(double? Fraction, TimeSpan? Remaining);

/// <summary>
/// Estima o progresso de uma varredura comparando os bytes lidos com o espaço ocupado da unidade.
/// A velocidade é suavizada (média móvel) para o tempo restante não pular a cada pasta, e a
/// porcentagem para em 99% até a leitura terminar de verdade, porque arquivos protegidos do
/// sistema entram no espaço ocupado mas não podem ser lidos.
/// </summary>
public sealed class ScanEstimator
{
    /// <summary>Antes disso a velocidade ainda oscila demais para valer uma estimativa.</summary>
    public static readonly TimeSpan WarmUp = TimeSpan.FromSeconds(3);

    private const double MaxFraction = 0.99;
    private const double RateSmoothing = 0.2;
    private const double RemainingSmoothing = 0.3;

    private readonly long? _expectedBytes;
    private long _lastBytes;
    private TimeSpan _lastElapsed;
    private double? _rate;
    private double? _remainingSeconds;

    /// <param name="expectedBytes">O tamanho que se espera ler (o espaço ocupado da unidade), ou nulo se não se sabe.</param>
    public ScanEstimator(long? expectedBytes) => _expectedBytes = expectedBytes is > 0 ? expectedBytes : null;

    /// <summary>Atualiza com o total lido até agora e o tempo desde o início.</summary>
    public ScanEstimate Update(long bytesRead, TimeSpan elapsed)
    {
        if (_expectedBytes is not long expected)
        {
            return new ScanEstimate(null, null);
        }

        var fraction = Math.Clamp((double)bytesRead / expected, 0, MaxFraction);
        var interval = (elapsed - _lastElapsed).TotalSeconds;
        if (interval >= 0.5)
        {
            var instant = Math.Max(0, bytesRead - _lastBytes) / interval;
            _rate = _rate is double rate ? rate + (RateSmoothing * (instant - rate)) : instant;
            _lastBytes = bytesRead;
            _lastElapsed = elapsed;
        }

        if (elapsed < WarmUp || _rate is not > 0 || fraction < 0.01)
        {
            return new ScanEstimate(fraction, null);
        }

        // Mistura a velocidade recente com a média desde o início: a recente reage, a média segura.
        var average = bytesRead / Math.Max(0.001, elapsed.TotalSeconds);
        var blended = (_rate.Value * 0.6) + (average * 0.4);
        var seconds = Math.Max(0, expected - bytesRead) / blended;
        _remainingSeconds = _remainingSeconds is double previous
            ? previous + (RemainingSmoothing * (seconds - previous))
            : seconds;

        return new ScanEstimate(fraction, TimeSpan.FromSeconds(_remainingSeconds.Value));
    }
}
