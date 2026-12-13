using System.Globalization;
using System.Text;

namespace Limpador.Core.QuickActions;

/// <summary>Um comando da busca rápida (Ctrl+K).</summary>
public sealed record QuickCommand(string Id, string Title, string Group, string Keywords = "", string Shortcut = "");

/// <summary>
/// Ordena comandos pelo que a pessoa digitou. Ignora acentos e maiúsculas, prefere começo de
/// palavra e aceita letras salteadas ("lmem" acha "Liberar memória").
/// </summary>
public static class CommandMatcher
{
    public static IReadOnlyList<QuickCommand> Rank(string? query, IEnumerable<QuickCommand> commands, int max = 8)
    {
        ArgumentNullException.ThrowIfNull(commands);
        var q = Normalize(query ?? string.Empty);
        if (q.Length == 0)
        {
            return [.. commands.Take(max)];
        }

        return [.. commands
            .Select((c, i) => (Command: c, Index: i, Score: Score(q, c)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Index)
            .Take(max)
            .Select(x => x.Command)];
    }

    /// <summary>0 quando não combina; quanto maior, melhor.</summary>
    public static int Score(string normalizedQuery, QuickCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var title = Normalize(command.Title);
        var keywords = Normalize(command.Keywords);

        if (title.StartsWith(normalizedQuery, StringComparison.Ordinal))
        {
            return 100;
        }

        if (title.Split(' ').Any(w => w.StartsWith(normalizedQuery, StringComparison.Ordinal)))
        {
            return 80;
        }

        if (title.Contains(normalizedQuery, StringComparison.Ordinal))
        {
            return 60;
        }

        if (keywords.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(w => w.StartsWith(normalizedQuery, StringComparison.Ordinal)))
        {
            return 50;
        }

        return IsSubsequence(normalizedQuery, title) ? 20 : 0;
    }

    /// <summary>Minúsculas e sem acentos: "Memória" vira "memoria".</summary>
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static bool IsSubsequence(string query, string text)
    {
        var j = 0;
        foreach (var c in text)
        {
            if (j < query.Length && c == query[j])
            {
                j++;
            }
        }

        return j == query.Length;
    }
}
