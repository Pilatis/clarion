using System.Collections.Frozen;
using System.Text;
using Clarion.Core.QuickActions;

namespace Clarion.Core.Assistant;

/// <summary>O básico de português que o chat precisa: separar palavras, achar a raiz e medir erro de digitação.</summary>
internal static class Portuguese
{
    private const int MinimumStem = 3;

    private static readonly FrozenSet<string> s_units = FrozenSet.ToFrozenSet(["hz", "ghz", "mhz", "kb", "mb", "gb", "tb", "mbps", "fps", "w", "graus", "mega", "gigas"]);

    /// <summary>Terminações, da mais longa para a mais curta. Tirar a mesma terminação dos dois lados é o que importa, não a gramática.</summary>
    private static readonly string[] s_endings =
    [
        "inhos", "inhas", "inho", "inha", "zinho", "zinha", "amentos", "imentos", "amento", "imento", "acoes", "icoes", "adores", "adoras", "acao", "icao", "ador", "adora", "idade",
        "assem", "issem", "aram", "avam", "eram", "iram", "ando", "endo", "indo", "aria", "eria", "iria", "ados", "adas", "idos", "idas",
        "ado", "ada", "ido", "ida", "ava", "ara", "ais", "eis", "oes", "aos", "ar", "er", "ir", "ou", "ei", "am", "em", "ao", "as", "es", "is", "os",
        "a", "e", "i", "o", "u", "s",
    ];

    /// <summary>Minúsculas, sem acento nem pontuação, e sem letra repetida por empolgação: "LEEENTO!!" vira "lento".</summary>
    public static string[] Words(string text)
    {
        var clean = new StringBuilder(text.Length);
        foreach (var c in CommandMatcher.Normalize(text))
        {
            var n = clean.Length;
            if (!char.IsAsciiLetterOrDigit(c))
            {
                clean.Append(' ');
            }
            else if (char.IsAsciiLetter(c) && n >= 2 && clean[n - 1] == c && clean[n - 2] == c)
            {
                clean.Length--; // a terceira igual: fica uma só
            }
            else
            {
                clean.Append(c);
            }
        }

        return [.. clean.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).SelectMany(SplitUnit)];
    }

    /// <summary>"144hz" e "8gb" viram "144 hz" e "8 gb": o número muda, o assunto é o mesmo.</summary>
    private static string[] SplitUnit(string word)
    {
        var digits = word.TakeWhile(char.IsAsciiDigit).Count();
        return digits > 0 && s_units.Contains(word[digits..]) ? [word[..digits], word[digits..]] : [word];
    }

    /// <summary>A raiz aproximada: "travando", "trava" e "travou" viram "trav".</summary>
    public static string Stem(string word)
    {
        if (word.Length <= MinimumStem || char.IsAsciiDigit(word[0]))
        {
            return word;
        }

        foreach (var ending in s_endings)
        {
            // Terminação longa em palavra curta quase sempre é outra palavra: "redação" não é "rede"
            var minimum = ending.Length > MinimumStem ? MinimumStem + 1 : MinimumStem;
            if (word.Length - ending.Length >= minimum && word.EndsWith(ending, StringComparison.Ordinal))
            {
                return word[..^ending.Length];
            }
        }

        return word;
    }

    /// <summary>
    /// Quantas letras trocadas, faltando, sobrando ou invertidas separam as duas palavras.
    /// Passou de <paramref name="limit"/>, devolve um número maior que ele.
    /// </summary>
    public static int Distance(string a, string b, int limit)
    {
        if (Math.Abs(a.Length - b.Length) > limit)
        {
            return limit + 1;
        }

        var before = new int[b.Length + 1];
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            var best = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                var value = Math.Min(Math.Min(current[j - 1], previous[j]) + 1, previous[j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    value = Math.Min(value, before[j - 2] + 1);
                }

                current[j] = value;
                best = Math.Min(best, value);
            }

            if (best > limit)
            {
                return limit + 1;
            }

            (before, previous, current) = (previous, current, before);
        }

        return previous[b.Length];
    }
}
