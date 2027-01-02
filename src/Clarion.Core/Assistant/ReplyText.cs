using System.Text.RegularExpressions;

namespace Clarion.Core.Assistant;

/// <summary>
/// Monta uma fala: <c>{dado}</c> é trocado pelo dado do PC, <c>||</c> separa jeitos de dizer a mesma coisa
/// e <c>??</c> separa o que dizer quando falta o dado. Sem dado e sem alternativa, a fala não sai: ela
/// nunca mostra um número que o PC não informou.
/// </summary>
internal static partial class ReplyText
{
    public static string? Fill(string template, IReadOnlyDictionary<string, string> facts, Random random)
    {
        foreach (var option in template.Split("??"))
        {
            var ways = option.Split("||");
            var text = ways[random.Next(ways.Length)].Trim();
            if (Names(text).All(facts.ContainsKey))
            {
                return Placeholder().Replace(text, m => facts[m.Groups[1].Value]);
            }
        }

        return null;
    }

    public static IEnumerable<string> Names(string template) => Placeholder().Matches(template).Select(m => m.Groups[1].Value);

    [GeneratedRegex(@"\{([a-z0-9_]+)\}")]
    private static partial Regex Placeholder();
}
