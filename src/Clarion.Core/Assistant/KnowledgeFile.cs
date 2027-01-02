using System.Collections.Frozen;

namespace Clarion.Core.Assistant;

/// <summary>
/// Lê os arquivos de conhecimento. O formato é de texto puro, para aumentar a base sem mexer no código;
/// está explicado em <c>Knowledge/LEIAME.md</c>. Um erro no arquivo para na hora, com a linha.
/// </summary>
internal static class KnowledgeFile
{
    private const string TopicMark = "==";

    private static readonly FrozenDictionary<string, ClariTone> s_tones = new Dictionary<string, ClariTone>
    {
        ["feliz"] = ClariTone.Happy,
        ["apontando"] = ClariTone.Pointing,
        ["preocupada"] = ClariTone.Worried,
        ["comemorando"] = ClariTone.Celebrating,
        ["procurando"] = ClariTone.Searching,
    }.ToFrozenDictionary();

    public static IEnumerable<KnowledgeTopic> Read(string text, string name, bool isSmallTalk = false)
    {
        KnowledgeTopic? topic = null;
        var parts = new Dictionary<TopicPart, List<string>>();
        List<string>? lines = null;
        var number = 0;

        foreach (var raw in text.Split('\n'))
        {
            number++;
            var line = raw.TrimEnd();
            if (line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith(TopicMark, StringComparison.Ordinal))
            {
                if (topic is not null)
                {
                    yield return Finish(topic, parts);
                }

                var (id, title) = Halves(line[TopicMark.Length..], '|') ?? throw Error("o assunto precisa de \"== nome | Título\"");
                topic = new KnowledgeTopic(id, title) { IsSmallTalk = isSmallTalk };
                parts = [];
                lines = null;
                continue;
            }

            if (topic is null)
            {
                if (line.Length > 0)
                {
                    throw Error("texto antes do primeiro assunto");
                }

                continue;
            }

            if (Halves(line, ':') is not (var key, var value) || !IsField(key))
            {
                if (lines is not null)
                {
                    lines.Add(line);
                }
                else if (line.Length > 0)
                {
                    throw Error("texto fora de um pedaço da resposta");
                }

                continue;
            }

            if (Enum.TryParse<TopicPart>(key, ignoreCase: true, out var part))
            {
                lines = [value];
                parts[part] = lines;
                continue;
            }

            lines = null;
            topic = key switch
            {
                "tom" => topic with { Tone = s_tones.TryGetValue(value, out var tone) ? tone : throw Error($"tom desconhecido: {value}") },
                "frases" => topic with { Questions = [.. topic.Questions, .. List(value, '|')] },
                "tags" => topic with { Keywords = value },
                "faz" => topic with { Command = value },
                "botoes" => topic with { Actions = [.. List(value, '|').Select(b => Halves(b, '>') is var (label, command) ? new ChatAction(label, command) : throw Error("o botão precisa de \"Texto > comando\""))] },
                "veja" => topic with { Related = List(value, ',') },
                _ => throw Error($"campo desconhecido: {key}"),
            };
        }

        if (topic is not null)
        {
            yield return Finish(topic, parts);
        }

        FormatException Error(string problem) => new($"{name}, linha {number}: {problem}.");
    }

    /// <summary>Um campo é uma palavra em minúsculas antes dos dois-pontos. "1. Abra: ..." é texto.</summary>
    private static bool IsField(string key) =>
        key is "tom" or "frases" or "tags" or "faz" or "botoes" or "veja" || (key.Length > 0 && char.IsAsciiLetterLower(key[0]) && Enum.TryParse<TopicPart>(key, ignoreCase: true, out _));

    private static KnowledgeTopic Finish(KnowledgeTopic topic, Dictionary<TopicPart, List<string>> parts) =>
        topic with { Parts = parts.ToFrozenDictionary(p => p.Key, p => Paragraphs(p.Value)) };

    /// <summary>Linha em branco separa uma fala da outra.</summary>
    private static IReadOnlyList<string> Paragraphs(List<string> lines) =>
        [.. string.Join('\n', lines).Split("\n\n").Select(p => p.Trim()).Where(p => p.Length > 0)];

    private static string[] List(string text, char separator) =>
        text.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static (string Left, string Right)? Halves(string text, char separator)
    {
        var at = text.IndexOf(separator, StringComparison.Ordinal);
        return at < 0 ? null : (text[..at].Trim(), text[(at + 1)..].Trim());
    }
}
