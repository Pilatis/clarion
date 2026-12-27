namespace Clarion.Core.Network;

/// <summary>Resumo de uma série de respostas de rede: média, oscilação e o que se perdeu.</summary>
/// <param name="Sent">Quantas perguntas foram feitas.</param>
/// <param name="Received">Quantas tiveram resposta.</param>
/// <param name="AverageMs">Tempo médio de resposta.</param>
/// <param name="JitterMs">Oscilação: quanto uma resposta difere da anterior, em média.</param>
/// <param name="MaximumMs">A resposta mais lenta.</param>
public sealed record PingStats(int Sent, int Received, double AverageMs, double JitterMs, double MaximumMs)
{
    public static PingStats Empty { get; } = new(0, 0, 0, 0, 0);

    public bool HasReplies => Received > 0;

    public int Lost => Sent - Received;

    public double LossPercent => Sent == 0 ? 0 : 100.0 * Lost / Sent;

    /// <summary>
    /// Uma nota só para comparar antes e depois: menor é melhor. A oscilação e a perda pesam mais
    /// que a média porque são elas que travam jogos e chamadas.
    /// </summary>
    public double Score => HasReplies ? AverageMs + (2 * JitterMs) + (10 * LossPercent) : double.PositiveInfinity;

    /// <summary>Junta as respostas (nulo = não respondeu).</summary>
    public static PingStats From(IEnumerable<double?> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var sent = 0;
        var received = 0;
        double sum = 0, max = 0, change = 0;
        var changes = 0;
        double? previous = null;
        foreach (var sample in samples)
        {
            sent++;
            if (sample is not { } ms)
            {
                continue;
            }

            received++;
            sum += ms;
            max = Math.Max(max, ms);
            if (previous is { } last)
            {
                change += Math.Abs(ms - last);
                changes++;
            }

            previous = ms;
        }

        return new PingStats(sent, received, received == 0 ? 0 : sum / received, changes == 0 ? 0 : change / changes, max);
    }
}
