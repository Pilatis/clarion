using System.Reflection;

namespace Clarion.Core.Assistant;

/// <summary>Um assunto com a nota que a frase deu a ele, de 0 a 1, ou pouco mais quando a frase é igual à da base.</summary>
internal readonly record struct TopicMatch(KnowledgeTopic Topic, double Score);

/// <summary>
/// Tudo o que a Clari sabe e como ela acha o assunto de uma frase. Cada assunto é comparado pelas tags:
/// uma tag rara ("bsod") vale mais que uma comum ("windows"), e uma palavra que a base não conhece
/// derruba a nota, para ela dizer que não sabe em vez de chutar. A outra metade da nota vem do
/// <see cref="PhraseClassifier"/>, que aprendeu com todas as frases da base.
/// </summary>
internal sealed class KnowledgeBase
{
    /// <summary>A partir daqui ela responde sem perguntar.</summary>
    public const double Sure = 0.42;

    /// <summary>A partir daqui ela pergunta "você quis dizer...?".</summary>
    public const double Maybe = 0.3;

    /// <summary>Numa frase que é mesmo de computador vale perguntar até com menos certeza.</summary>
    public const double MaybeInside = 0.22;

    /// <summary>Metade da nota vem da frase mais parecida; a outra metade, do treino.</summary>
    private const double LearnedShare = 0.5;

    private const double Exact = 1.1;
    private const double QuestionShare = 0.6;
    private const double KeywordWeight = 0.85;
    private const double TextWeight = 0.35;

    /// <summary>"Vida" aparece em "vida do SSD", mas sozinha não prova que o assunto é esse.</summary>
    private const double ForeignCredit = 0.5;

    /// <summary>
    /// Quanto pesa uma palavra que a base não conhece. Numa frase de computador ela quase sempre é só um
    /// jeito de contar a história; fora disso, avisa que o assunto é outro.
    /// </summary>
    private const double UnknownInside = 0.45;

    private const double UnknownOutside = 1.2;

    /// <summary>Sem nenhuma palavra de computador, só uma combinação muito boa passa.</summary>
    private const double OutsideCredit = 0.66;

    /// <summary>E com uma palavra de outro assunto ("gato", "receita"), nem isso.</summary>
    private const double ForeignOutsideCredit = 0.5;

    /// <summary>Desempata pelas palavras comuns: "você é o ChatGPT?" não é "ChatGPT no computador".</summary>
    private const double WordingBonus = 0.06;

    private const string SmallTalkFile = "conversa";

    private static readonly Lazy<KnowledgeBase> s_default = new(Load);

    private readonly Dictionary<string, KnowledgeTopic> _topics;
    private readonly List<Entry> _entries;
    private readonly Dictionary<string, double> _rarity = new(StringComparer.Ordinal);
    private readonly double _unknown;
    private readonly PhraseClassifier _classifier;

    public KnowledgeBase(Lexicon lexicon, IEnumerable<KnowledgeTopic> topics)
    {
        Lexicon = lexicon;
        _topics = topics.ToDictionary(t => t.Id, StringComparer.Ordinal);
        foreach (var topic in _topics.Values)
        {
            lexicon.Learn(topic.Questions.Append(topic.Keywords).Append(topic.Title).SelectMany(Portuguese.Words));
        }

        _entries = [.. _topics.Values.Select(t => Entry.From(t, lexicon))];
        foreach (var name in _entries.SelectMany(e => e.Main.Keys))
        {
            _rarity[name] = _rarity.GetValueOrDefault(name) + 1;
        }

        foreach (var (name, count) in _rarity)
        {
            _rarity[name] = Math.Log(1 + (_entries.Count / count));
        }

        _unknown = Math.Log(1 + _entries.Count);
        _classifier = new PhraseClassifier([.. _entries.SelectMany((e, i) => e.Phrases.Select(p => (p, i)))], _entries.Count);
    }

    /// <summary>A base que vem dentro do app. Só é lida na primeira conversa.</summary>
    public static KnowledgeBase Default => s_default.Value;

    public Lexicon Lexicon { get; }

    public IReadOnlyCollection<KnowledgeTopic> Topics => _topics.Values;

    public KnowledgeTopic? Find(string id) => _topics.GetValueOrDefault(id);

    /// <summary>Os assuntos que mais combinam com a frase, do melhor para o pior.</summary>
    public IReadOnlyList<TopicMatch> Rank(Phrase phrase, int max = 4)
    {
        var tags = phrase.Tags.Select(t => (t.Name, Weight: t.Weight * Rarity(t, phrase.IsAboutComputer))).ToList();
        var total = tags.Sum(t => t.Weight);
        if (phrase.ContentWords == 0 || total <= 0)
        {
            // Só palavras comuns ("e aí, como vai?"): vale apenas a frase igual à da base
            return [.. _entries.Where(e => e.Texts.Contains(phrase.Text)).Select(e => new TopicMatch(e.Topic, Exact))];
        }

        var norm = tags.Sum(t => t.Weight * t.Weight);
        var learned = _classifier.Predict(phrase);
        return [.. _entries
            .Select((e, i) => new TopicMatch(e.Topic, e.Texts.Contains(phrase.Text) ? Exact : Score(e, phrase, tags, norm, total, learned[i])))
            .Where(m => m.Score > 0)
            .OrderByDescending(m => m.Score)
            .ThenBy(m => m.Topic.IsSmallTalk)
            .Take(max)];
    }

    private double Score(Entry entry, Phrase phrase, List<(string Name, double Weight)> tags, double norm, double total, double learned)
    {
        var covered = 0.0;
        foreach (var (name, weight) in tags)
        {
            covered += weight * (entry.Main.TryGetValue(name, out var main) ? main * (Lexicon.IsForeign(name) ? ForeignCredit : 1) : entry.Text.Contains(name) ? TextWeight : 0);
        }

        var closest = 0.0;
        foreach (var question in entry.Questions)
        {
            double shared = 0, size = 0;
            foreach (var (name, own) in question)
            {
                var weight = own * _rarity[name];
                size += weight * weight;
                foreach (var tag in tags)
                {
                    if (tag.Name == name)
                    {
                        shared += weight * tag.Weight;
                    }
                }
            }

            closest = Math.Max(closest, size > 0 ? shared / Math.Sqrt(size * norm) : 0);
        }

        var wording = entry.Wordings.Max(w => (double)w.Count(phrase.Words.Contains) / (w.Count + phrase.Words.Count));
        var similar = Math.Min(1, (QuestionShare * closest) + ((1 - QuestionShare) * covered / total) + (WordingBonus * wording));
        var credit = phrase.IsAboutComputer ? 1
            : tags.Exists(t => Lexicon.IsForeign(t.Name)) ? ForeignOutsideCredit
            : entry.Topic.IsSmallTalk && tags.TrueForAll(t => _rarity.ContainsKey(t.Name)) ? 1
            : OutsideCredit;
        return credit * (((1 - LearnedShare) * similar) + (LearnedShare * learned));
    }

    private double Rarity(Tag tag, bool isAboutComputer)
    {
        if (tag.IsExtra && !_rarity.ContainsKey(tag.Name))
        {
            return 0;
        }

        var rarity = _rarity.GetValueOrDefault(tag.Name, _unknown);
        return _rarity.ContainsKey(tag.Name) && !Lexicon.IsForeign(tag.Name) ? rarity : rarity * (isAboutComputer ? UnknownInside : UnknownOutside);
    }

    private static KnowledgeBase Load()
    {
        var assembly = typeof(KnowledgeBase).Assembly;
        var prefix = typeof(KnowledgeBase).Namespace + ".Knowledge.";
        var files = assembly.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal)
            .ToDictionary(n => n[prefix.Length..].Replace(".txt", string.Empty, StringComparison.Ordinal), n => ReadText(assembly, n));
        files.Remove("palavras", out var words);
        return new KnowledgeBase(new Lexicon(words!), files.SelectMany(f => KnowledgeFile.Read(f.Value, f.Key + ".txt", f.Key == SmallTalkFile)));
    }

    private static string ReadText(Assembly assembly, string resource)
    {
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
        return reader.ReadToEnd().Replace("\r", string.Empty, StringComparison.Ordinal);
    }

    /// <summary>Um assunto já separado em tags, para comparar rápido.</summary>
    private sealed record Entry(
        KnowledgeTopic Topic,
        IReadOnlyList<Phrase> Phrases,
        IReadOnlyList<Dictionary<string, double>> Questions,
        Dictionary<string, double> Main,
        HashSet<string> Text,
        HashSet<string> Texts,
        IReadOnlyList<HashSet<string>> Wordings)
    {
        public static Entry From(KnowledgeTopic topic, Lexicon lexicon)
        {
            var phrases = topic.Questions.Append(topic.Title).Select(lexicon.Read).ToList();
            var main = lexicon.Read(topic.Keywords).Tags.ToDictionary(t => t.Name, _ => KeywordWeight, StringComparer.Ordinal);
            foreach (var tag in phrases.SelectMany(p => p.Tags))
            {
                main[tag.Name] = 1;
            }

            var text = topic.Parts.Values.SelectMany(p => p).SelectMany(Portuguese.Words).Select(Portuguese.Stem).ToHashSet(StringComparer.Ordinal);
            return new Entry(
                topic,
                phrases,
                [.. phrases.Select(p => p.Tags.ToDictionary(t => t.Name, t => t.Weight, StringComparer.Ordinal))],
                main,
                text,
                phrases.Select(p => p.Text).ToHashSet(StringComparer.Ordinal),
                [.. phrases.Select(p => p.Words.ToHashSet(StringComparer.Ordinal))]);
        }
    }
}
