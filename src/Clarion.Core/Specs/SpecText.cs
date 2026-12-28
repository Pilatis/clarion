using System.Globalization;
using System.Text.RegularExpressions;

namespace Clarion.Core.Specs;

/// <summary>Arruma o que vem do Windows para a pessoa ler: nomes, unidades e tipos.</summary>
public static partial class SpecText
{
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Textos que os fabricantes deixam sem preencher. Não são resposta.</summary>
    private static readonly string[] s_blanks =
    [
        "to be filled by o.e.m.", "to be filled by oem", "default string", "system product name", "system manufacturer", "system serial number",
        "system version", "base board serial number", "not specified", "not applicable", "not available", "unknown", "undefined", "none", "n/a", "o.e.m.", "oem", "invalid", "empty", "123456789",
    ];

    /// <summary>O texto sem espaços sobrando, ou nulo quando o fabricante não preencheu.</summary>
    public static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var clean = Spaces().Replace(text.Replace('\0', ' '), " ").Trim();
        return clean.Length == 0 || clean.All(c => c is '0' or 'F' or '.' or '-' or ' ' or 'X')
            || Array.Exists(s_blanks, b => clean.Equals(b, StringComparison.OrdinalIgnoreCase)) ? null : clean;
    }

    /// <summary>"Intel(R) Core(TM) i5-9400F CPU @ 2.90GHz" vira "Intel Core i5-9400F".</summary>
    public static string Processor(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Spaces().Replace(ProcessorNoise().Replace(name, " "), " ").Trim();
    }

    public static string Maker(string? maker) => Clean(maker) switch
    {
        null => string.Empty,
        "GenuineIntel" => "Intel",
        "AuthenticAMD" => "AMD",
        "ASUSTeK COMPUTER INC." => "ASUS",
        "Gigabyte Technology Co., Ltd." => "Gigabyte",
        "Micro-Star International Co., Ltd." or "Micro-Star International Co., Ltd" => "MSI",
        { } other => MakerCode().IsMatch(other) ? string.Empty : other,
    };

    public static string? MemoryType(int? smbios) => smbios switch
    {
        20 => "DDR",
        21 or 22 => "DDR2",
        24 => "DDR3",
        26 => "DDR4",
        27 => "LPDDR",
        28 => "LPDDR2",
        29 => "LPDDR3",
        30 => "LPDDR4",
        34 => "DDR5",
        35 => "LPDDR5",
        _ => null,
    };

    /// <summary>Memória é contada de 1.024 em 1.024: "16 GB", "512 MB".</summary>
    public static string Memory(ulong bytes) => bytes >= 1UL << 30
        ? ((double)bytes / (1UL << 30)).ToString("0.#", s_culture) + " GB"
        : ((double)bytes / (1UL << 20)).ToString("0", s_culture) + " MB";

    public static string? Gigahertz(int? megahertz) => megahertz is > 0 ? (megahertz.Value / 1000.0).ToString("0.00", s_culture) + " GHz" : null;

    public static string? Cache(long? kilobytes) => kilobytes switch
    {
        null or <= 0 => null,
        < 1024 => $"{kilobytes} KB",
        { } k => (k / 1024.0).ToString("0.#", s_culture) + " MB",
    };

    /// <summary>Velocidade de um cabo ou Wi-Fi: "1 Gb/s", "433 Mb/s".</summary>
    public static string? Link(long? bits) => bits switch
    {
        null or <= 0 => null,
        >= 1_000_000_000 => (bits.Value / 1e9).ToString("0.##", s_culture) + " Gb/s",
        _ => (bits.Value / 1e6).ToString("0", s_culture) + " Mb/s",
    };

    public static string? Day(DateTime? date) => date?.ToString("dd/MM/yyyy", s_culture);

    public static string? OnOff(bool? value) => value switch { true => "Ligada", false => "Desligada", _ => null };

    /// <summary>"1 monitor", "2 monitores".</summary>
    public static string Count(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";

    /// <summary>Alguns pentes de memória só trazem o código do fabricante ("04CB", "0x80CE").</summary>
    [GeneratedRegex(@"^(0x)?[0-9A-F]{4,}$")]
    private static partial Regex MakerCode();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\((R|TM|C)\)|\bCPU\b|\bProcessor\b|\b\d+-Core\b|\b\w+-Core\b|@.*$|\bwith Radeon.*$|\bw/ Radeon.*$|\b\d+th Gen\b", RegexOptions.IgnoreCase)]
    private static partial Regex ProcessorNoise();
}
