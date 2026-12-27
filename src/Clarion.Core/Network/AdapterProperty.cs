using System.Text.RegularExpressions;

namespace Clarion.Core.Network;

/// <summary>Uma opção do driver do adaptador (a aba "Avançado" no Gerenciador de Dispositivos).</summary>
public sealed record AdapterProperty(
    string Keyword,
    string DisplayName,
    string? CurrentValue,
    IReadOnlyList<string> ValidValues,
    IReadOnlyList<string> ValidNames);

/// <summary>A opção "banda preferida" do adaptador, já interpretada.</summary>
/// <param name="Keyword">Nome interno da opção no driver.</param>
/// <param name="CurrentValue">Valor de agora, para poder voltar.</param>
/// <param name="FiveGhzValue">Valor que prefere 5 GHz.</param>
public sealed partial record BandPreference(string Keyword, string CurrentValue, string FiveGhzValue)
{
    public bool AlreadyPrefersFive => string.Equals(CurrentValue, FiveGhzValue, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Procura a opção entre as do driver. Cada fabricante dá um nome e o Windows traduz o texto,
    /// então o que vale é o conjunto: fala de banda preferida e tem uma escolha de 5 GHz que não obriga.
    /// </summary>
    public static BandPreference? Find(IEnumerable<AdapterProperty> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        foreach (var property in properties)
        {
            var text = property.Keyword + " " + property.DisplayName;
            if (!BandWord().IsMatch(text) || !PreferWord().IsMatch(text) || property.CurrentValue is not { Length: > 0 } current
                || property.ValidNames.Count != property.ValidValues.Count)
            {
                continue;
            }

            for (var i = 0; i < property.ValidNames.Count; i++)
            {
                var name = property.ValidNames[i];
                if (FiveGhz().IsMatch(name) && !OtherBand().IsMatch(name) && !OnlyWord().IsMatch(name))
                {
                    return new BandPreference(property.Keyword, current, property.ValidValues[i]);
                }
            }
        }

        return null;
    }

    [GeneratedRegex("band", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BandWord();

    [GeneratedRegex("prefer", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PreferWord();

    [GeneratedRegex(@"(?<![\d.,])5([.,]\d)?\s*G", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FiveGhz();

    [GeneratedRegex(@"2[.,]4|(?<![\d.,])6\s*G", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OtherBand();

    [GeneratedRegex(@"\bonly\b|somente|apenas|\bsó\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OnlyWord();
}

/// <summary>Sinal do Wi-Fi: força e faixa.</summary>
public sealed record WifiSignal(int QualityPercent, int? FrequencyMhz)
{
    public bool IsWeak => QualityPercent < 50;

    /// <summary>"2,4 GHz", "5 GHz", "6 GHz" ou nulo se o Windows não contou.</summary>
    public string? Band => FrequencyMhz switch
    {
        >= 2400 and < 2500 => "2,4 GHz",
        >= 4900 and < 5925 => "5 GHz",
        >= 5925 and < 7200 => "6 GHz",
        _ => null,
    };

    public bool IsTwoPointFour => Band == "2,4 GHz";

    /// <summary>A documentação diz MHz no nome e kHz no texto: aceita os dois.</summary>
    public static int? NormalizeMhz(long frequency) => frequency switch
    {
        <= 0 => null,
        > 100_000 => (int)(frequency / 1000),
        _ => (int)frequency,
    };

    /// <summary>Faixa pelo número do canal, para Windows que não informa a frequência. Canais até 14 são 2,4 GHz.</summary>
    public static int? FrequencyFromChannel(long channel) => channel switch
    {
        14 => 2484,
        >= 1 and <= 13 => 2407 + (5 * (int)channel),
        >= 32 and <= 177 => 5000 + (5 * (int)channel),
        _ => null,
    };
}
