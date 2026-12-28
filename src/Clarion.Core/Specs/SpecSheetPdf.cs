using System.Globalization;
using System.Text;

namespace Clarion.Core.Specs;

/// <summary>
/// Escreve a ficha técnica em PDF. Usa só as fontes que todo leitor de PDF já tem, então não precisa
/// de biblioteca e o arquivo fica com poucos KB.
/// </summary>
public static class SpecSheetPdf
{
    private const double PageWidth = 595;
    private const double PageHeight = 842;
    private const double Margin = 50;
    private const double Bottom = 62;
    private const double ValueLeft = 210;
    private const double TextSize = 9.5;
    private const double LineHeight = 14;
    private const double SectionGap = 14;
    private const double HeadingHeight = 24;

    private const string Ink = "0.08 0.09 0.11";
    private const string Muted = "0.36 0.38 0.44";
    private const string Accent = "0.06 0.46 0.43";
    private const string Rule = "0.85 0.86 0.89";

    private static readonly Encoding s_latin = CodePagesEncodingProvider.Instance.GetEncoding(
        1252, new EncoderReplacementFallback("?"), DecoderFallback.ReplacementFallback)!;

    public static byte[] Write(SpecSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return Assemble(Layout(sheet));
    }

    // ---------- Páginas ----------

    private static List<StringBuilder> Layout(SpecSheet sheet)
    {
        var pages = new List<StringBuilder>();
        var page = NewPage();
        var y = PageHeight - Margin - 20;
        Text(page, "F2", 22, Ink, Margin, y, SpecSheet.Title);
        Text(page, "F1", TextSize, Muted, PageWidth - Margin - PdfText.Width(sheet.DateText, TextSize), y, sheet.DateText);
        y -= 14;
        page.Append(Invariant($"q {Margin} {y} {PageWidth - (2 * Margin)} 3 re W n /S1 sh Q\n"));
        y -= 6;

        foreach (var section in sheet.Sections)
        {
            var first = PdfText.Wrap(section.Lines[0].Value, TextSize, PageWidth - Margin - ValueLeft).Count;

            // O título nunca fica sozinho no fim da página.
            if (y - SectionGap - HeadingHeight - (first * LineHeight) < Bottom)
            {
                page = NewPage();
                y = PageHeight - Margin;
            }

            y -= SectionGap + 11;
            Text(page, "F2", 11.5, Accent, Margin, y, section.Title);
            y -= 6;
            page.Append(Invariant($"{Rule} RG 0.7 w {Margin} {y} m {PageWidth - Margin} {y} l S\n"));
            y -= 1;
            foreach (var line in section.Lines)
            {
                var value = PdfText.Wrap(line.Value, TextSize, PageWidth - Margin - ValueLeft);
                var label = PdfText.Wrap(line.Label, TextSize, ValueLeft - Margin - 12);
                var height = Math.Max(value.Count, label.Count) * LineHeight;
                if (y - height < Bottom)
                {
                    page = NewPage();
                    y = PageHeight - Margin;
                }

                for (var i = 0; i < label.Count; i++)
                {
                    Text(page, "F1", TextSize, Muted, Margin, y - ((i + 1) * LineHeight) + 2, label[i]);
                }

                for (var i = 0; i < value.Count; i++)
                {
                    Text(page, "F1", TextSize, Ink, ValueLeft, y - ((i + 1) * LineHeight) + 2, value[i]);
                }

                y -= height;
            }
        }

        for (var i = 0; i < pages.Count; i++)
        {
            var number = $"Página {i + 1} de {pages.Count}";
            Text(pages[i], "F1", 8, Muted, Margin, 36, "Feita com o Clarion, com os dados que o Windows e as peças informam.");
            Text(pages[i], "F1", 8, Muted, PageWidth - Margin - PdfText.Width(number, 8), 36, number);
        }

        return pages;

        StringBuilder NewPage()
        {
            pages.Add(new StringBuilder());
            return pages[^1];
        }
    }

    private static void Text(StringBuilder page, string font, double size, string color, double x, double y, string text) =>
        page.Append(Invariant($"BT /{font} {size} Tf {color} rg {x:0.##} {y:0.##} Td (")).Append(Escape(text)).Append(") Tj ET\n");

    private static string Escape(string text) => text
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("(", "\\(", StringComparison.Ordinal)
        .Replace(")", "\\)", StringComparison.Ordinal)
        .Replace('\r', ' ')
        .Replace('\n', ' ');

    // ---------- Arquivo ----------

    /// <summary>Junta os objetos e a tabela que diz em que byte cada um começa.</summary>
    private static byte[] Assemble(List<StringBuilder> pages)
    {
        const int firstPage = 7;
        var kids = string.Join(' ', Enumerable.Range(0, pages.Count).Select(i => $"{firstPage + (i * 2)} 0 R"));
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /Lang (pt-BR) /ViewerPreferences << /DisplayDocTitle true >> >>",
            $"<< /Type /Pages /Kids [{kids}] /Count {pages.Count} >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>",
            Invariant($"<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [{Margin} 0 {PageWidth - Margin} 0] /Function << /FunctionType 2 /Domain [0 1] /C0 [0.176 0.831 0.749] /C1 [0.545 0.361 0.965] /N 1 >> >>"),
            $"<< /Title ({Escape(SpecSheet.Title)}) /Producer (Clarion) >>",
        };
        for (var i = 0; i < pages.Count; i++)
        {
            objects.Add(Invariant($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth} {PageHeight}] /Contents {firstPage + (i * 2) + 1} 0 R /Resources << /Font << /F1 3 0 R /F2 4 0 R >> /Shading << /S1 5 0 R >> >> >>"));
            var content = pages[i].ToString();
            objects.Add($"<< /Length {s_latin.GetByteCount(content)} >>\nstream\n{content}\nendstream");
        }

        using var file = new MemoryStream();
        Add("%PDF-1.4\n");
        var starts = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            starts.Add(file.Position);
            Add($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var table = file.Position;
        Add($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var start in starts)
        {
            Add($"{start:D10} 00000 n \n");
        }

        Add($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R /Info 6 0 R >>\nstartxref\n{table}\n%%EOF\n");
        return file.ToArray();

        void Add(string text) => file.Write(s_latin.GetBytes(text));
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
