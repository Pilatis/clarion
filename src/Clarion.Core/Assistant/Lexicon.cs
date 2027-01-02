namespace Clarion.Core.Assistant;

/// <summary>Uma marca tirada da frase, com o peso que ela tem: a raiz de uma palavra, um conceito ou o tipo da pergunta.</summary>
/// <remarks><see cref="IsExtra"/>: Só ajuda quando combina: se nenhum assunto usa a marca, ela não derruba a nota.</remarks>
internal readonly record struct Tag(string Name, double Weight, bool IsExtra = false);

/// <summary>A frase depois de arrumada.</summary>
/// <param name="Words">Todas as palavras, já sem gíria e com os erros corrigidos.</param>
/// <param name="Tags">O que importa para achar o assunto.</param>
/// <param name="ContentWords">Quantas palavras dizem algo sobre o assunto (o resto é "como", "meu", "para").</param>
/// <param name="IsAboutComputer">Tem ao menos uma palavra do mundo do computador ("pc", "wifi", "travou").</param>
internal sealed record Phrase(IReadOnlyList<string> Words, IReadOnlyList<Tag> Tags, int ContentWords, bool IsAboutComputer)
{
    /// <summary>As palavras com espaço nas pontas, para procurar expressões inteiras.</summary>
    public string Text { get; } = " " + string.Join(' ', Words) + " ";

    public bool Has(params ReadOnlySpan<string> expressions)
    {
        foreach (var expression in expressions)
        {
            if (Text.Contains(" " + expression + " ", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Jeitos de continuar o assunto sem dizer o nome dele.</summary>
internal enum FollowUp
{
    None,
    Sim,
    Nao,
    Passos,
    Porque,
    Cuidado,
    Persiste,
    Mais,
    Resolveu,
}

/// <summary>
/// O vocabulário da Clari: troca gíria e abreviação, corrige erro de digitação, junta sinônimos num
/// conceito só e percebe o tipo da pergunta. Vem do arquivo <c>palavras.txt</c>.
/// </summary>
internal sealed class Lexicon
{
    private const double StemWithConcept = 0.55;
    private const double ConceptWeight = 1;
    private const double KindWeight = 0.45;

    /// <summary>"Gasolina" e "carnaval" avisam que a conversa saiu do computador.</summary>
    private const double ForeignWeight = 1.8;

    private const char ForeignMark = '?';
    private const int LongestExpression = 4;
    private const int ShortWord = 5;

    /// <summary>Palavras a mais numa continuação: "ok, e como faço isso?". Com mais que isso, é outra pergunta.</summary>
    private const int FollowUpSlack = 2;

    private readonly Dictionary<string, string[]> _swaps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _concepts = new(StringComparer.Ordinal);
    private readonly List<(FollowUp Kind, string[] Words)> _followUps = [];
    private readonly HashSet<string> _orders = new(StringComparer.Ordinal);
    private readonly HashSet<string> _leadIns = new(StringComparer.Ordinal);
    private readonly HashSet<string> _greetings = new(StringComparer.Ordinal);
    private readonly HashSet<string> _empty = new(StringComparer.Ordinal);
    private readonly HashSet<string> _foreign = new(StringComparer.Ordinal);
    private readonly HashSet<string> _computer = new(StringComparer.Ordinal);
    private readonly HashSet<string> _known = new(StringComparer.Ordinal);
    private readonly HashSet<string> _knownStems = new(StringComparer.Ordinal);
    private ILookup<char, string> _byInitial = Array.Empty<string>().ToLookup(w => w[0]);

    public Lexicon(string source)
    {
        var section = string.Empty;
        foreach (var raw in source.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            if (line[0] == '[')
            {
                section = line.Trim('[', ']');
                continue;
            }

            switch (section)
            {
                case "vazias":
                    _empty.UnionWith(Portuguese.Words(line));
                    break;
                case "estranhas":
                    _foreign.UnionWith(Portuguese.Words(line));
                    break;
                case "computador":
                    _computer.UnionWith(Portuguese.Words(line).Select(Portuguese.Stem));
                    Learn(Portuguese.Words(line));
                    break;
                case "trocas":
                    AddSwap(line);
                    break;
                case "conceitos":
                    AddConcept(line);
                    break;
                case "ordens":
                    _orders.UnionWith(Portuguese.Words(line));
                    break;
                case "antes do pedido":
                    _leadIns.UnionWith(Portuguese.Words(line));
                    break;
                case "cumprimentos":
                    _greetings.UnionWith(Portuguese.Words(line));
                    break;
                case "continuar":
                    AddFollowUp(line);
                    break;
                default:
                    throw new FormatException($"palavras.txt: linha fora de uma seção conhecida: {line}");
            }
        }

        Learn(_empty);
        Learn(_orders);
        Learn(_foreign);
        Learn(_greetings);
        Learn(_followUps.SelectMany(f => f.Words));
        Learn(_swaps.Keys.SelectMany(k => k.Split(' ')));
        Learn(_swaps.Values.SelectMany(v => v));
    }

    public static bool IsForeign(string tag) => tag[0] == ForeignMark;

    /// <summary>Palavras que aparecem na base viram vocabulário: só se corrige para palavra conhecida.</summary>
    public void Learn(IEnumerable<string> words)
    {
        foreach (var word in words)
        {
            if (_known.Add(word))
            {
                _knownStems.Add(Portuguese.Stem(word));
            }
        }

        _byInitial = _known.Where(w => w.Length >= 4 && char.IsAsciiLetter(w[0])).ToLookup(w => w[0]);
    }

    public bool Knows(string word) => _known.Contains(word) || _knownStems.Contains(Portuguese.Stem(word));

    public Phrase Read(string text)
    {
        var words = Swap([.. Swap(Portuguese.Words(text)).Select(Correct)]);
        var tags = new Dictionary<string, Tag>(StringComparer.Ordinal);
        var covered = new bool[words.Count];
        for (var i = 0; i < words.Count; i++)
        {
            for (var size = Math.Min(LongestExpression, words.Count - i); size > 0; size--)
            {
                if (_concepts.TryGetValue(StemKey(words, i, size), out var concepts))
                {
                    concepts.ForEach(c => tags["@" + c] = new Tag("@" + c, ConceptWeight));
                    Array.Fill(covered, true, i, size);
                }
            }
        }

        var content = 0;
        var negated = false;
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            if (_empty.Contains(word) && !covered[i])
            {
                negated |= word is "nao" or "nem" or "sem" or "parou";
                continue;
            }

            content++;
            var stem = Portuguese.Stem(word);
            if (_foreign.Contains(word) && !covered[i])
            {
                var name = ForeignMark + word;
                tags.TryAdd(name, new Tag(name, ForeignWeight));
            }
            else
            {
                tags.TryAdd(stem, new Tag(stem, covered[i] ? StemWithConcept : 1, IsExtra: covered[i]));
            }

            if (negated)
            {
                tags.TryAdd("nao+" + stem, new Tag("nao+" + stem, StemWithConcept, IsExtra: true));
                negated = false;
            }
        }

        var phrase = new Phrase(words, [], content, words.Any(w => _computer.Contains(Portuguese.Stem(w))));
        foreach (var kind in Kinds(phrase))
        {
            tags["#" + kind] = new Tag("#" + kind, KindWeight, IsExtra: true);
        }

        return phrase with { Tags = [.. tags.Values] };
    }

    /// <summary>
    /// A frase só continua a conversa ("e como faço isso?", "não funcionou", "sim")? Só vale quando não
    /// sobra nenhum assunto novo nela: "o mouse não funcionou" é outra coisa.
    /// </summary>
    public FollowUp FindFollowUp(Phrase phrase)
    {
        var kind = FollowUp.None;
        var longest = 0;
        foreach (var (candidate, words) in _followUps)
        {
            if (words.Length > longest && phrase.Words.Count <= words.Length + FollowUpSlack && phrase.Has(string.Join(' ', words))
                && phrase.Words.All(w => words.Contains(w) || _empty.Contains(w) || _greetings.Contains(w)))
            {
                (kind, longest) = (candidate, words.Length);
            }
        }

        return kind;
    }

    /// <summary>É um pedido para fazer ("libera a memória"), não uma pergunta ("como libero a memória?").</summary>
    public bool IsOrder(Phrase phrase) =>
        !phrase.Has("como", "por que", "posso", "devo", "nao")
        && phrase.Words.SkipWhile(w => _leadIns.Contains(w) && !_orders.Contains(w)).FirstOrDefault() is { } first
        && _orders.Contains(first);

    /// <summary>Tira o "oi, tudo bem" do começo quando vem um pedido junto.</summary>
    public string WithoutGreeting(string text)
    {
        var words = Portuguese.Words(text);
        var start = 0;
        while (start < words.Length && _greetings.Contains(words[start]))
        {
            start++;
        }

        return start > 0 && words.Skip(start).Any(w => !_empty.Contains(w)) ? string.Join(' ', words.Skip(start)) : text;
    }

    /// <summary>O tipo da pergunta muda a resposta: "qual é a minha placa de vídeo" não é "o que é placa de vídeo".</summary>
    private static IEnumerable<string> Kinds(Phrase phrase)
    {
        if (phrase.Has("o que e", "que e", "o que sao", "que sao", "significa", "o que quer dizer", "para que serve", "o que faz"))
        {
            yield return "oque";
        }

        if (phrase.Has("diferenca", "ou", "melhor que", "versus"))
        {
            yield return "comparar";
        }

        if (phrase.Has("vale a pena", "melhor", "recomenda", "comprar", "escolher", "indica", "preciso de"))
        {
            yield return "escolher";
        }

        var asksValue = phrase.Has("qual", "quais", "quanto", "quantos", "quanta", "quantas", "que", "ver", "saber", "descobrir", "mostra", "mostrar", "me diz", "me fala");
        if (asksValue && phrase.Has("meu", "minha", "meus", "minhas", "eu tenho", "tenho", "nesse pc", "neste pc", "desse pc", "deste pc", "do pc", "no pc"))
        {
            yield return "meu";
        }
    }

    /// <summary>"qdo", "vc" e "wi fi" viram "quando", "voce" e "wifi". A expressão mais longa vence.</summary>
    private List<string> Swap(string[] words)
    {
        var result = new List<string>(words.Length);
        for (var i = 0; i < words.Length;)
        {
            var size = Math.Min(LongestExpression, words.Length - i);
            string[]? swap = null;
            while (size > 0 && !_swaps.TryGetValue(Key(words, i, size), out swap))
            {
                size--;
            }

            if (swap is null)
            {
                result.Add(words[i++]);
            }
            else
            {
                result.AddRange(swap);
                i += size;
            }
        }

        return result;
    }

    /// <summary>
    /// Corrige só o que não existe no vocabulário e só quando há uma palavra bem parecida, com a mesma
    /// letra inicial. Palavra curta não se corrige: "bolo" não é "solo".
    /// </summary>
    private string Correct(string word)
    {
        if (word.Length < 4 || char.IsAsciiDigit(word[0]) || Knows(word))
        {
            return word;
        }

        var limit = word.Length >= 9 ? 2 : 1;
        var best = word;
        var bestDistance = limit + 1;
        foreach (var candidate in _byInitial[word[0]])
        {
            // Palavra curta: só vale letra faltando, sobrando ou invertida ("lnto", "tealc"), não trocada:
            // "bolo" não é "bola" e "tesla" não é "tecla"
            if (word.Length <= ShortWord && (candidate.Length == word.Length ? !IsShuffled(word, candidate) : word.Length == 4 && candidate.Length != 5))
            {
                continue;
            }

            var distance = Portuguese.Distance(word, candidate, limit);
            if (distance < bestDistance || (distance == bestDistance && distance <= limit && string.CompareOrdinal(candidate, best) < 0))
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        return bestDistance <= limit ? best : word;
    }

    private static bool IsShuffled(string a, string b) => a.Order().SequenceEqual(b.Order());

    private void AddSwap(string line)
    {
        var (from, to) = Halves(line, '=');
        var target = Portuguese.Words(to);
        foreach (var expression in from.Split(','))
        {
            _swaps[string.Join(' ', Portuguese.Words(expression))] = target;
        }
    }

    private void AddFollowUp(string line)
    {
        var (name, expressions) = Halves(line, ':');
        var kind = Enum.Parse<FollowUp>(name.Trim(), ignoreCase: true);
        _followUps.AddRange(expressions.Split(',').Select(e => (kind, Portuguese.Words(e))));
    }

    private void AddConcept(string line)
    {
        var (name, expressions) = Halves(line, ':');
        foreach (var expression in expressions.Split(','))
        {
            var words = Portuguese.Words(expression);
            Learn(words);
            var key = StemKey(words, 0, words.Length);
            if (!_concepts.TryGetValue(key, out var list))
            {
                _concepts[key] = list = [];
            }

            list.Add(name.Trim());
        }
    }

    private static (string Left, string Right) Halves(string line, char separator)
    {
        var at = line.IndexOf(separator, StringComparison.Ordinal);
        return at > 0 ? (line[..at], line[(at + 1)..]) : throw new FormatException($"palavras.txt: falta \"{separator}\" em: {line}");
    }

    /// <summary>A expressão pela raiz das palavras, para "placas de vídeo" valer o mesmo que "placa de vídeo".</summary>
    /// <remarks>Palavra comum fica inteira: "para" e "parou" têm a mesma raiz e não têm nada a ver.</remarks>
    private string StemKey(IReadOnlyList<string> words, int start, int size) =>
        string.Join(' ', words.Skip(start).Take(size).Select(w => _empty.Contains(w) ? w : Portuguese.Stem(w)));

    private static string Key(string[] words, int start, int size) => string.Join(' ', words.Skip(start).Take(size));
}
