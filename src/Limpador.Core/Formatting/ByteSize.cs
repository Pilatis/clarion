using System.Globalization;

namespace Limpador.Core.Formatting;

/// <summary>Formata tamanhos em bytes no padrão brasileiro: "3,2 GB".</summary>
public static class ByteSize
{
    private static readonly string[] s_units = ["B", "KB", "MB", "GB", "TB"];
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");

    public static string Format(long bytes) => bytes < 0 ? "-" + Format((ulong)(-bytes)) : Format((ulong)bytes);

    public static string Format(ulong bytes)
    {
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < s_units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        var format = unit == 0 || value >= 100 ? "0" : "0.#";
        return value.ToString(format, s_culture) + " " + s_units[unit];
    }
}
