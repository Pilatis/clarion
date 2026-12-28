using System.Globalization;
using System.Text;

namespace Clarion.Core.Network;

/// <summary>Os textos da página Conexão que dependem de números.</summary>
public static class ConnectionText
{
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>O Windows mede a resposta em milissegundos inteiros: abaixo de 1, só dá para dizer isso.</summary>
    public static string Ms(double value) => value < 1 ? "menos de 1 ms" : value.ToString(value < 9.95 ? "0.#" : "0", s_culture) + " ms";

    /// <summary>Uma perda pequena nunca aparece como zero.</summary>
    public static string Percent(double value) => value switch
    {
        <= 0 => "0%",
        < 0.1 => "menos de 0,1%",
        < 9.95 => value.ToString("0.#", s_culture) + "%",
        _ => value.ToString("0", s_culture) + "%",
    };

    /// <summary>
    /// Velocidade no jeito dos planos de internet, na unidade que mostra o número: "640 b/s",
    /// "12,4 kb/s", "3,42 Mb/s". Só é "0 b/s" quando não passou nada.
    /// </summary>
    public static string Speed(double bitsPerSecond)
    {
        var (value, unit) = bitsPerSecond switch
        {
            <= 0 => (0, "b/s"),
            < 999.5 => (Math.Max(1, bitsPerSecond), "b/s"),
            < 999_500 => (bitsPerSecond / 1_000, "kb/s"),
            < 999_500_000 => (bitsPerSecond / 1_000_000, "Mb/s"),
            _ => (bitsPerSecond / 1_000_000_000, "Gb/s"),
        };
        var format = unit == "b/s" || value >= 99.95 ? "0" : value >= 9.995 || unit == "kb/s" ? "0.0" : "0.00";
        return $"{value.ToString(format, s_culture)} {unit}";
    }

    public static string Change(string what, double? before, double after) =>
        before is { } b ? $"{what} de {Bare(b)} para {Ms(after)}" : $"{what} em {Ms(after)}";

    /// <summary>A diferença que mais aparece: ping, oscilação ou perda.</summary>
    public static string Change(PingStats before, PingStats after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (!before.HasReplies)
        {
            return $"Ping em {Ms(after.AverageMs)}";
        }

        var ping = before.AverageMs - after.AverageMs;
        var jitter = 2 * (before.JitterMs - after.JitterMs);
        var loss = 10 * (before.LossPercent - after.LossPercent);
        return loss > ping && loss > jitter ? $"Perda de {Percent(before.LossPercent)} para {Percent(after.LossPercent)}"
            : jitter > ping ? $"Oscilação de {Bare(before.JitterMs)} para {Ms(after.JitterMs)}"
            : $"Ping de {Bare(before.AverageMs)} para {Ms(after.AverageMs)}";
    }

    /// <summary>"9 s", "2 min", "1 h 05 min".</summary>
    public static string HowLong(TimeSpan duration) => duration.TotalSeconds switch
    {
        < 60 => $"{Math.Max(1, Math.Round(duration.TotalSeconds)):0} s",
        < 3600 => $"{Math.Round(duration.TotalMinutes):0} min",
        _ => $"{Math.Floor(duration.TotalHours):0} h {duration.Minutes:00} min",
    };

    /// <summary>"Hoje, 14:23", "Ontem, 11:06", "Quinta, 20:41", "12/12, 08:15".</summary>
    public static string When(DateTimeOffset when, DateTimeOffset now)
    {
        var local = when.ToOffset(now.Offset);
        var days = (now.Date - local.Date).Days;
        var day = days switch
        {
            <= 0 => "Hoje",
            1 => "Ontem",
            < 7 => Capital(local.ToString("dddd", s_culture).Replace("-feira", string.Empty, StringComparison.Ordinal)),
            _ => local.ToString("dd/MM", s_culture),
        };
        return $"{day}, {local.ToString("HH:mm", s_culture)}";
    }

    public static string Cause(DropCause cause) => cause switch
    {
        DropCause.Wifi => "Wi-Fi",
        DropCause.Router => "Roteador",
        DropCause.Operator => "Operadora",
        _ => "Sem culpado",
    };

    public static string Explain(DropCause cause) => cause switch
    {
        DropCause.Wifi => "O Wi-Fi do PC desconectou",
        DropCause.Router => "O roteador parou de responder",
        DropCause.Operator => "O roteador respondia. A falha foi depois dele",
        _ => "Não deu para saber onde foi a falha",
    };

    /// <summary>Uma frase sobre o período.</summary>
    /// <param name="slots">As barras do período.</param>
    /// <param name="period">"Nas últimas 24 horas", "Nos últimos 7 dias".</param>
    public static string Summary(IReadOnlyList<HistorySlot> slots, string period)
    {
        ArgumentNullException.ThrowIfNull(slots);
        var total = HourReading.Combine(default, slots.Select(s => s.Reading));
        if (total is null)
        {
            return "Ainda não há medições. Deixe o Clarion aberto e eu acompanho";
        }

        var unstable = slots.Sum(s => s.UnstableHours);
        var hours = unstable == 1 ? "1 hora" : $"{unstable} horas";
        return (total.Drops, unstable) switch
        {
            (0, 0) when total.Samples == 0 && total.Covered > TimeSpan.FromMinutes(5) => $"{period}, a internet funcionou, mas esta rede não responde ao ping",
            (0, 0) when !total.HasEnough => $"{period}, medi pouco tempo para dizer como foi",
            (0, 0) => $"{period}, a internet ficou estável",
            (0, _) => $"{period}, a internet oscilou em {hours}",
            (_, 0) => $"{period}, a internet caiu {Times(total.Drops)}",
            _ => $"{period}, a internet caiu {Times(total.Drops)} e oscilou em {hours}",
        };
    }

    /// <summary>"1 vez", "3 vezes".</summary>
    public static string Times(int count) => count == 1 ? "1 vez" : $"{count.ToString("N0", s_culture)} vezes";

    /// <summary>O texto para mandar ao suporte da operadora. Não leva nome de rede, endereço nem lista de apps.</summary>
    public static string SupportReport(PathReading? reading, DateTimeOffset? testedAt, WifiSignal? signal, ConnectionHistory history, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(history);
        var text = new StringBuilder();
        text.AppendLine(s_culture, $"Relatório da conexão, {now:dd/MM/yyyy HH:mm}");
        if (reading is not null && testedAt is { } at)
        {
            text.AppendLine().AppendLine(s_culture, $"Teste de {at:dd/MM/yyyy HH:mm} ({(reading.IsWifi ? "Wi-Fi" : "cabo")})");
            Line(text, "Do PC até o roteador", reading.Router);
            Line(text, "Até a operadora", reading.Operator);
            Line(text, "Até a internet", reading.Internet);
            if (signal is not null)
            {
                text.AppendLine(s_culture, $"Sinal do Wi-Fi: {signal.QualityPercent}%{(signal.Band is { } band ? $" em {band}" : string.Empty)}");
            }

            text.AppendLine(Conclusion(Diagnosis.From(reading).Verdict));
        }

        var drops = history.Drops.Where(d => now - d.Start < TimeSpan.FromDays(7)).OrderByDescending(d => d.Start).ToList();
        if (HourReading.Combine(default, history.LastDays(now, 7).Select(d => d.Reading)) is { } week)
        {
            text.AppendLine().Append(s_culture, $"Últimos 7 dias: ping médio {Ms(week.AveragePing)}");
            text.Append(week.MaximumPing is { } slowest ? $", maior {Ms(slowest)}" : string.Empty);
            text.Append(week.LossPercent is { } loss ? $", perda {Percent(loss)}" : string.Empty);
            text.AppendLine(s_culture, $" ({week.Samples:N0} medidas)");
        }

        text.AppendLine().AppendLine(s_culture, $"Quedas nos últimos 7 dias: {drops.Count}");
        foreach (var drop in drops.Take(20))
        {
            text.AppendLine(s_culture, $"- {drop.Start.ToOffset(now.Offset):dd/MM HH:mm}, por {HowLong(drop.Duration)}. {Explain(drop.Cause)}.");
        }

        text.AppendLine().Append("Medido pelo Clarion neste computador. Só conta o tempo em que ele estava ligado.");
        return text.ToString();
    }

    private static string Conclusion(Verdict verdict) => verdict switch
    {
        Verdict.Great => "Conclusão: a conexão estava boa no momento do teste.",
        Verdict.LocalNetwork => "Conclusão: o atraso começa entre o PC e o roteador.",
        Verdict.Operator => "Conclusão: até o roteador está bom. O atraso aparece depois dele.",
        Verdict.OperatorDown => "Conclusão: o roteador responde, mas a internet não.",
        Verdict.RouterDown => "Conclusão: o roteador não respondeu.",
        Verdict.NoNetwork => "Conclusão: o PC estava sem rede.",
        _ => "Conclusão: não deu para conferir todos os trechos.",
    };

    private static void Line(StringBuilder text, string name, PingStats stats) =>
        text.AppendLine(stats.HasReplies
            ? $"{name}: ping {Ms(stats.AverageMs)}, oscilação {Ms(stats.JitterMs)}, perda {Percent(stats.LossPercent)} ({stats.Sent} medidas)"
            : $"{name}: sem resposta ao teste");

    private static string Bare(double value) => Ms(value)[..^3];

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpper(text[0], s_culture) + text[1..];
}
