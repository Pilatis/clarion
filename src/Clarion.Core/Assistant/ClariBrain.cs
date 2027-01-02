namespace Clarion.Core.Assistant;

/// <summary>
/// A "cabeça" da Clari no chat. É uma IA de texto simples, feita para o Clarion, que roda inteira no PC:
/// entende a frase pelo <see cref="Lexicon"/>, acha o assunto na <see cref="KnowledgeBase"/> e monta a
/// resposta juntando os textos do assunto com os dados do PC (<see cref="PcFacts"/>). Não inventa: o que
/// ela não sabe, ela diz que não sabe. Guarda o assunto da conversa para entender "e como faço isso?".
/// </summary>
public sealed class ClariBrain
{
    private const int MaxActions = 4;

    /// <summary>Quanto o assunto anterior ajuda uma frase curta como "e no notebook?".</summary>
    private const double Echo = 0.5;

    /// <summary>O segundo assunto com pelo menos esta fração da nota do primeiro também merece um botão.</summary>
    private const double CloseCall = 0.55;

    /// <summary>Para dizer que a pessoa falou de duas coisas, o trecho precisa ser bem claro.</summary>
    private const double ClearPiece = 0.62;

    private const int ShortPhrase = 2;

    private readonly Random _random;
    private readonly KnowledgeBase _knowledge;
    private KnowledgeTopic? _topic;
    private IReadOnlyList<ChatAction> _offered = [];

    public ClariBrain(Random? random = null)
        : this(KnowledgeBase.Default, random)
    {
    }

    internal ClariBrain(KnowledgeBase knowledge, Random? random = null)
    {
        _knowledge = knowledge;
        _random = random ?? Random.Shared;
    }

    public static IReadOnlyList<ChatAction> Suggestions { get; } =
    [
        new("Como está meu PC?", "chat:status"),
        new("O que tem no meu PC?", "chat:pecas"),
        new("Meu PC está lento", "chat:lento"),
        new("Liberar espaço", "chat:disco"),
        new("O que você sabe?", "chat:ajuda"),
    ];

    /// <summary>A primeira mensagem quando o chat abre.</summary>
    public ChatReply Welcome(ChatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var greeting = context.Hour switch
        {
            < 5 => "Oi! Trabalhando tarde, hein?",
            < 12 => "Bom dia!",
            < 18 => "Boa tarde!",
            _ => "Boa noite!",
        };
        return Offer(new ChatReply(
            [$"{greeting} Eu sou a Clari, a assistente do Clarion.", Pick("Pergunta qualquer coisa de computador, ou sobre este PC aqui. Se preferir, toca numa opção:", "Em que posso ajudar hoje? Pode perguntar do seu jeito ou tocar numa opção:")],
            Suggestions));
    }

    /// <summary>Descobre o assunto de uma mensagem. Nulo quando não entendeu.</summary>
    public static string? Classify(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new ClariBrain(KnowledgeBase.Default).Understand(text, phrase: null) is [{ Score: >= KnowledgeBase.Sure } best, ..] ? best.Topic.Id : null;
    }

    /// <summary>Responde ao que a pessoa digitou.</summary>
    public ChatReply Reply(string text, ChatContext context)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(context);
        var phrase = _knowledge.Lexicon.Read(text);
        if (Continue(_knowledge.Lexicon.FindFollowUp(phrase), context) is { } continued)
        {
            return continued;
        }

        var matches = Understand(text, phrase);
        if (matches is not [var best, ..] || best.Score < (phrase.IsAboutComputer ? KnowledgeBase.MaybeInside : KnowledgeBase.Maybe))
        {
            return phrase.ContentWords == 0 && _topic is { IsSmallTalk: false } current ? StillAbout(current) : Lost();
        }

        if (best.Score < KnowledgeBase.Sure)
        {
            return DidYouMean(matches);
        }

        if (_knowledge.Lexicon.IsOrder(_knowledge.Lexicon.Read(_knowledge.Lexicon.WithoutGreeting(text))) && OrderFor(best.Topic, phrase) is { } order)
        {
            _topic = best.Topic;
            return Offer(new ChatReply([], [], ClariTone.Pointing, order));
        }

        var reply = Answer(best.Topic, TopicPart.Resposta, context);
        if (matches is [_, var runnerUp, ..] && !best.Topic.IsSmallTalk && !runnerUp.Topic.IsSmallTalk && runnerUp.Score >= best.Score * CloseCall)
        {
            // Quase empate: responde o mais provável e deixa o outro a um toque
            reply = Offer(reply with { Actions = [.. reply.Actions.Where(a => a.Topic != runnerUp.Topic.Id).Take(MaxActions - 1), ChatAction.About(runnerUp.Topic.Title, runnerUp.Topic.Id)] });
        }

        return SecondTopic(text, best.Topic) is { } second ? Offer(WithSecond(reply, best.Topic, second)) : reply;
    }

    /// <summary>Responde a um assunto ou a um pedaço dele, como "tela-azul/passos" (usado pelos botões <c>chat:</c>).</summary>
    public ChatReply Topic(string topic, ChatContext context)
    {
        ArgumentNullException.ThrowIfNull(topic);
        ArgumentNullException.ThrowIfNull(context);
        var (id, part) = topic.Split('/') is [var left, var right] && Enum.TryParse<TopicPart>(right, ignoreCase: true, out var parsed)
            ? (left, parsed)
            : (topic, TopicPart.Resposta);
        return _knowledge.Find(id) is { } found ? Answer(found, found.Has(part) ? part : TopicPart.Resposta, context) : Lost();
    }

    // ---------- Entender ----------

    /// <summary>
    /// Os assuntos prováveis. Compara a frase inteira e cada trecho dela, porque muita gente conta a história
    /// antes de perguntar. Uma frase curta também é lida junto do assunto anterior.
    /// </summary>
    internal IReadOnlyList<TopicMatch> Understand(string text, Phrase? phrase)
    {
        var lexicon = _knowledge.Lexicon;
        var whole = _knowledge.Rank(phrase ?? lexicon.Read(text));
        var clean = lexicon.WithoutGreeting(text);
        var best = whole;
        foreach (var piece in Pieces(clean).Prepend(clean))
        {
            var matches = _knowledge.Rank(lexicon.Read(piece));
            if (matches.Count > 0 && (best.Count == 0 || Beats(matches[0], best[0])))
            {
                best = matches;
            }
        }

        if (phrase is { ContentWords: <= ShortPhrase } && _topic is { IsSmallTalk: false } && (best.Count == 0 || best[0].Score < KnowledgeBase.Sure))
        {
            var echo = lexicon.Read(_topic.Title).Tags.Select(t => t with { Weight = t.Weight * Echo });
            var joined = _knowledge.Rank(phrase with { Tags = [.. phrase.Tags.Concat(echo).DistinctBy(t => t.Name)] });
            if (joined.Count > 0 && joined[0].Topic != _topic && (best.Count == 0 || joined[0].Score > best[0].Score))
            {
                return joined;
            }
        }

        return best;
    }

    /// <summary>Um assunto de verdade ganha de conversa fiada, mesmo com nota menor.</summary>
    private static bool Beats(TopicMatch candidate, TopicMatch current) =>
        candidate.Topic.IsSmallTalk == current.Topic.IsSmallTalk
            ? candidate.Score > current.Score
            : current.Topic.IsSmallTalk ? candidate.Score >= KnowledgeBase.Sure : current.Score < KnowledgeBase.Sure && candidate.Score > current.Score;

    private KnowledgeTopic? SecondTopic(string text, KnowledgeTopic first) => Pieces(text)
        .Select(p => _knowledge.Lexicon.Read(p))
        .Where(p => p.ContentWords > 1)
        .Select(p => _knowledge.Rank(p, max: 1))
        .Where(m => m is [{ Score: >= ClearPiece, Topic.IsSmallTalk: false }])
        .Select(m => m[0].Topic)
        .FirstOrDefault(t => t != first);

    /// <summary>Um assunto próximo ganha só o botão; um bem diferente merece também uma fala.</summary>
    private static ChatReply WithSecond(ChatReply reply, KnowledgeTopic first, KnowledgeTopic second)
    {
        var isNear = first.Related.Contains(second.Id) || second.Related.Contains(first.Id);
        return reply with
        {
            Messages = isNear ? reply.Messages : [.. reply.Messages, $"Você também falou de outra coisa. Quer ver \"{second.Title}\" depois?"],
            Actions = [.. reply.Actions.Where(a => a.Topic != second.Id).Take(MaxActions - 1), ChatAction.About(second.Title, second.Id)],
        };
    }

    /// <summary>Os trechos de uma frase com mais de uma ideia. Vazio quando é uma só.</summary>
    private static string[] Pieces(string text)
    {
        var pieces = text.Replace(" mas ", ",", StringComparison.OrdinalIgnoreCase).Replace(" e ", ",", StringComparison.OrdinalIgnoreCase)
            .Split([',', '.', ';', '!', '?', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return pieces.Length > 1 ? pieces : [];
    }

    private static ChatAction? OrderFor(KnowledgeTopic topic, Phrase phrase)
    {
        if (phrase.Has("abre", "abrir", "abra", "ir", "vai", "va"))
        {
            return topic.Actions.FirstOrDefault(a => a.CommandId.StartsWith("ir:", StringComparison.Ordinal));
        }

        return topic.Command is { } command ? new ChatAction(topic.Title, command) : null;
    }

    // ---------- Continuar a conversa ----------

    private ChatReply? Continue(FollowUp followUp, ChatContext context)
    {
        switch (followUp)
        {
            case FollowUp.Sim when _offered.Count > 0:
                var chosen = _offered[0];
                return chosen.Topic is { } topic ? Topic(topic, context) : Offer(new ChatReply([], [], ClariTone.Pointing, chosen));
            case FollowUp.Nao when _offered.Count > 0:
                return Offer(new ChatReply([Pick("Tudo bem! Se precisar de outra coisa, é só escrever.", "Sem problema. Fico por aqui se precisar.")], []));
            case FollowUp.Resolveu when _topic is not null:
                return Offer(new ChatReply([Pick("Boa! Fico feliz que deu certo.", "Que ótimo! Problema resolvido.")], [new("Como está meu PC?", "chat:status")], ClariTone.Celebrating));
            case FollowUp.Passos:
                return Part(TopicPart.Passos, context);
            case FollowUp.Porque:
                return Part(TopicPart.Porque, context);
            case FollowUp.Cuidado:
                // Sobre uma ação do Clarion, ou sem assunto, a dúvida é se o app pode apagar algo
                return _topic is { IsSmallTalk: false } && (_topic.Has(TopicPart.Cuidado) || _topic.Command is null)
                    ? Part(TopicPart.Cuidado, context)
                    : Topic("seguro", context);
            case FollowUp.Persiste:
                return Part(TopicPart.Persiste, context);
            case FollowUp.Mais:
                return Part(TopicPart.Mais, context);
            default:
                return null;
        }
    }

    /// <summary>"Não funcionou" logo de cara: falta saber o quê.</summary>
    private ChatReply AskSubject() => Offer(new ChatReply(
        [Pick("Me conta do que você está falando? O que está acontecendo com o PC?", "Sobre o quê? Me diz o que está acontecendo que eu te ajudo.")], Suggestions, ClariTone.Searching));

    /// <summary>Um pedaço do assunto atual. Sem esse pedaço, ela admite e oferece o que tem por perto.</summary>
    private ChatReply Part(TopicPart part, ChatContext context)
    {
        if (_topic is not { IsSmallTalk: false } topic)
        {
            return AskSubject();
        }

        if (topic.Has(part))
        {
            return Answer(topic, part, context);
        }

        // "Explica melhor" e "não funcionou" ainda podem ser respondidos com outro pedaço
        var other = part switch
        {
            TopicPart.Mais => [TopicPart.Porque, TopicPart.Passos],
            TopicPart.Persiste => [TopicPart.Passos, TopicPart.Mais],
            TopicPart.Passos => [TopicPart.Mais],
            _ => Array.Empty<TopicPart>(),
        };
        if (other.Where(topic.Has).Cast<TopicPart?>().FirstOrDefault() is { } near)
        {
            return Answer(topic, near, context);
        }

        return Offer(new ChatReply([$"Sobre \"{topic.Title}\", o que eu sei é o que eu já contei. Talvez um destes ajude:"], ActionsFor(topic, part), ClariTone.Pointing));
    }

    // ---------- Responder ----------

    private ChatReply Answer(KnowledgeTopic topic, TopicPart part, ChatContext context)
    {
        _topic = topic;
        if (topic.Id == "status")
        {
            return Offer(Status(context));
        }

        var facts = PcFacts.From(context);
        var messages = topic.Parts.GetValueOrDefault(part, []).Select(t => ReplyText.Fill(t, facts, _random)).OfType<string>().ToList();
        if (messages.Count == 0)
        {
            messages.Add("Ainda não consegui ler isso neste PC. Tenta de novo daqui a pouquinho.");
        }

        var tone = topic.Id switch
        {
            "memoria" when context.IsMemoryHigh => ClariTone.Worried,
            "disco" when context.IsDiskLow => ClariTone.Worried,
            _ => topic.Tone,
        };
        return Offer(new ChatReply(messages, ActionsFor(topic, part), tone));
    }

    /// <summary>Os botões: primeiro o que o Clarion faz sozinho, depois os outros pedaços e os assuntos próximos.</summary>
    private IReadOnlyList<ChatAction> ActionsFor(KnowledgeTopic topic, TopicPart shown)
    {
        var actions = new List<ChatAction>(topic.Actions);
        AddPart(TopicPart.Passos, "Passo a passo");
        AddPart(TopicPart.Persiste, "Não resolveu");
        AddPart(TopicPart.Porque, "Por que acontece?");
        AddPart(TopicPart.Mais, "Saber mais");
        actions.AddRange(topic.Related.Select(_knowledge.Find).OfType<KnowledgeTopic>().Select(t => ChatAction.About(t.Title, t.Id)));
        return [.. actions.DistinctBy(a => a.CommandId).Take(MaxActions)];

        void AddPart(TopicPart part, string label)
        {
            if (part != shown && topic.Has(part))
            {
                actions.Add(ChatAction.About(label, $"{topic.Id}/{part.ToString().ToLowerInvariant()}"));
            }
        }
    }

    private ChatReply DidYouMean(IReadOnlyList<TopicMatch> matches) => Offer(new ChatReply(
        [Pick("Não tenho certeza se entendi. É sobre isto?", "Acho que peguei, mas quero confirmar. É um destes?")],
        [.. matches.Where(m => m.Score >= matches[0].Score / 2).Take(MaxActions - 1).Select(m => ChatAction.About(m.Topic.Title, m.Topic.Id))],
        ClariTone.Searching));

    /// <summary>"Ele é bom?" depois de falar do processador: ela não sabe, mas não perde o assunto.</summary>
    private ChatReply StillAbout(KnowledgeTopic topic) => Offer(new ChatReply(
        [$"Ainda é sobre \"{topic.Title}\"? Me conta com mais algumas palavras, ou escolhe uma destas:"], ActionsFor(topic, TopicPart.Resposta), ClariTone.Searching));

    private ChatReply Lost() => Offer(new ChatReply(
        [
            Pick("Essa eu não sei responder.", "Hmm, essa eu não entendi.", "Ops, não peguei essa."),
            "Eu entendo de computador: peças, Windows, internet, segurança, programas e este PC aqui. Tenta escrever de outro jeito, ou escolhe uma destas:",
        ],
        Suggestions,
        ClariTone.Worried));

    private static ChatReply Status(ChatContext context)
    {
        var facts = PcFacts.From(context);
        var lines = new List<string>();
        var tone = ClariTone.Happy;
        if (context.HealthScore is { } score)
        {
            (var text, tone) = score switch
            {
                >= 80 => ($"Seu PC está ótimo: índice de saúde {score} de 100!", ClariTone.Celebrating),
                >= 55 => ($"Seu PC está ok, índice de saúde {score} de 100. Dá para melhorar.", ClariTone.Pointing),
                _ => ($"Seu PC precisa de atenção: índice de saúde {score} de 100.", ClariTone.Worried),
            };
            lines.Add(text);
        }

        lines.Add(string.Join('\n', new[]
        {
            $"• Memória: {context.MemoryPercent:0}% em uso",
            Detail("Disco", "livre", " livres"),
            Detail("Lixo encontrado", "lixo"),
            Detail("Discos", "disco_saude"),
            Detail("Temperatura", "temperatura_avaliacao"),
            Detail("Proteção", "protecao"),
        }.OfType<string>()));

        var actions = new List<ChatAction>
        {
            facts.TryGetValue("lixo", out var junk) ? new($"Limpar {junk}", "limpeza-rapida") : new("Procurar lixo", "analisar-lixo"),
        };
        if (context.MemoryPercent >= 70)
        {
            actions.Add(new("Liberar memória", "liberar-memoria"));
        }

        actions.Add(new("Está lento? Medir", "por-que-lento"));
        actions.Add(new("Abrir o início", "ir:inicio"));
        lines.Add("O que você quer fazer?");
        return new ChatReply(lines, actions, tone);

        string? Detail(string label, string fact, string suffix = "") => facts.TryGetValue(fact, out var value) ? $"• {label}: {value}{suffix}" : null;
    }

    /// <summary>Guarda o que foi oferecido: um "sim" depois vale o primeiro botão.</summary>
    private ChatReply Offer(ChatReply reply)
    {
        _offered = reply.Actions;
        return reply;
    }

    private string Pick(params string[] options) => options[_random.Next(options.Length)];
}
