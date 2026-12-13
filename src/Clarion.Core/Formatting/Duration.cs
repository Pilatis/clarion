namespace Clarion.Core.Formatting;

/// <summary>Textos curtos de tempo, como "cerca de 3 min restantes".</summary>
public static class Duration
{
    /// <summary>Tempo restante, arredondado do jeito que uma pessoa falaria.</summary>
    public static string Remaining(TimeSpan remaining)
    {
        var seconds = remaining.TotalSeconds;
        return seconds switch
        {
            < 10 => "quase lá",
            < 60 => $"cerca de {Math.Max(10, Math.Round(seconds / 5) * 5):0} s restantes",
            < 90 => "cerca de 1 min restante",
            < 3600 => $"cerca de {Math.Round(seconds / 60):0} min restantes",
            _ => $"cerca de {Math.Floor(seconds / 3600):0} h {Math.Floor(seconds % 3600 / 60):0} min restantes",
        };
    }

    /// <summary>Tempo decorrido: "42 s", "3 min 05 s", "1 h 02 min".</summary>
    public static string Elapsed(TimeSpan elapsed) => elapsed.TotalSeconds switch
    {
        < 60 => $"{Math.Floor(elapsed.TotalSeconds):0} s",
        < 3600 => $"{elapsed.Minutes} min {elapsed.Seconds:00} s",
        _ => $"{Math.Floor(elapsed.TotalHours):0} h {elapsed.Minutes:00} min",
    };
}
