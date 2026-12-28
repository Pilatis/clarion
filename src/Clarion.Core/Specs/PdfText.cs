using System.Text;

namespace Clarion.Core.Specs;

/// <summary>Mede e quebra textos na fonte Helvetica, que é a da ficha técnica.</summary>
internal static class PdfText
{
    /// <summary>Largura de cada caractere, do espaço ao til, em milésimos do tamanho da letra.</summary>
    private static readonly short[] s_widths =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,
    ];

    public static double Width(string text, double size) => text.Normalize(NormalizationForm.FormD).Sum(Width) * size / 1000;

    /// <summary>Quebra nos espaços. Uma palavra maior que a linha é cortada para não sair da folha.</summary>
    public static IReadOnlyList<string> Wrap(string text, double size, double width)
    {
        var lines = new List<string>();
        var line = string.Empty;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var rest = word;
            var joined = line.Length == 0 ? rest : line + " " + rest;
            if (Width(joined, size) <= width)
            {
                line = joined;
                continue;
            }

            if (line.Length > 0)
            {
                lines.Add(line);
            }

            while (Width(rest, size) > width)
            {
                var fits = rest.Length - 1;
                while (fits > 1 && Width(rest[..fits], size) > width)
                {
                    fits--;
                }

                lines.Add(rest[..fits]);
                rest = rest[fits..];
            }

            line = rest;
        }

        lines.Add(line);
        return lines;
    }

    /// <summary>O acento solto não ocupa espaço: "ã" tem a largura de "a".</summary>
    private static int Width(char c) => c switch
    {
        >= ' ' and <= '~' => s_widths[c - ' '],
        >= '\u0300' and <= '\u036F' => 0,
        '×' => 584,
        '°' => 400,
        _ => 556,
    };
}
