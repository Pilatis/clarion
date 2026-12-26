using System.Globalization;

namespace Clarion.Core.Schedule;

/// <summary>De quanto em quanto tempo o Clarion procura lixo sozinho.</summary>
public enum ScanFrequency
{
    Daily,
    Weekly,
}

/// <summary>
/// Quando a análise automática deve rodar. Se o PC estava desligado no horário marcado,
/// ela roda na próxima vez que o Clarion estiver aberto (uma vez só, não acumula).
/// Tudo em horário local, que é o que a pessoa escolheu.
/// </summary>
public sealed record ScanSchedule(ScanFrequency Frequency, DayOfWeek Day, int Hour)
{
    private static readonly CultureInfo s_ptBr = CultureInfo.GetCultureInfo("pt-BR");

    public int SafeHour => Math.Clamp(Hour, 0, 23);

    /// <summary>O último horário marcado que já passou (ou é agora).</summary>
    public DateTime LastSlot(DateTime now)
    {
        var slot = now.Date.AddHours(SafeHour);
        if (Frequency == ScanFrequency.Daily)
        {
            return slot <= now ? slot : slot.AddDays(-1);
        }

        var back = ((int)now.DayOfWeek - (int)Day + 7) % 7;
        slot = slot.AddDays(-back);
        return slot <= now ? slot : slot.AddDays(-7);
    }

    /// <summary>O próximo horário marcado depois de agora.</summary>
    public DateTime NextSlot(DateTime now) => LastSlot(now).AddDays(Frequency == ScanFrequency.Daily ? 1 : 7);

    /// <summary>
    /// Deve rodar agora? Sem registro de execução anterior não roda: quem chama guarda "agora"
    /// como ponto de partida, para não analisar no mesmo minuto em que a pessoa liga a opção.
    /// </summary>
    public bool IsDue(DateTime now, DateTime? lastRun) => lastRun is { } last && last < LastSlot(now);

    /// <summary>"segunda, 29/12 às 10:00" ou "amanhã às 10:00".</summary>
    public string Describe(DateTime now)
    {
        var next = NextSlot(now);
        var time = next.ToString("HH:mm", s_ptBr);
        if (next.Date == now.Date)
        {
            return $"hoje às {time}";
        }

        if (next.Date == now.Date.AddDays(1))
        {
            return $"amanhã às {time}";
        }

        return $"{next.ToString("dddd, dd/MM", s_ptBr)} às {time}";
    }
}
