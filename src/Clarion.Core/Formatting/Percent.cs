using System.Globalization;

namespace Clarion.Core.Formatting;

/// <summary>
/// Formata porcentagens de uso no padrão brasileiro, com mais casas quando o valor é pequeno,
/// para um programa que usa um pouco de CPU não aparecer como "0%".
/// </summary>
public static class Percent
{
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>"0%", "&lt;0,01%", "0,25%", "3,4%", "27%".</summary>
    public static string Format(double value) => value switch
    {
        <= 0 or double.NaN => "0%",
        < 0.01 => "<0,01%",
        < 1 => value.ToString("0.0#", s_culture) + "%",
        < 10 => value.ToString("0.0", s_culture) + "%",
        _ => value.ToString("0", s_culture) + "%",
    };
}
