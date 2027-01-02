using Clarion.Core.Assistant;

namespace Clarion.Core.Tests.Assistant;

/// <summary>Confere a base de textos: um botão que não leva a lugar nenhum só apareceria na mão da pessoa.</summary>
public class KnowledgeTests
{
    private static readonly string[] s_commands =
    [
        "liberar-memoria", "limpeza-rapida", "analisar-lixo", "por-que-lento", "verificar-virus", "testar-conexao", "reparar-internet",
        "conferir-pecas", "configuracao-pc", "ficha-tecnica", "arquivos-pesados", "tema", "tour", "chat",
    ];

    private static readonly string[] s_pages =
    [
        "inicio", "protecao", "limpeza", "memoria", "conexao", "analise", "configuracoes", "saude", "arquivos", "duplicados", "programas",
        "processos", "inicializacao", "drivers", "lento", "ferramentas",
    ];

    private static IReadOnlyCollection<KnowledgeTopic> Topics => KnowledgeBase.Default.Topics;

    [Fact]
    public void Every_topic_has_an_answer() => Assert.Empty(Topics.Where(t => !t.Has(TopicPart.Resposta)).Select(t => t.Id));

    [Fact]
    public void Related_topics_exist() =>
        Assert.Empty(Topics.SelectMany(t => t.Related.Where(r => KnowledgeBase.Default.Find(r) is null).Select(r => $"{t.Id} > {r}")));

    [Fact]
    public void Buttons_lead_somewhere()
    {
        var commands = Topics.SelectMany(t => t.Actions.Select(a => a.CommandId).Append(t.Command).OfType<string>().Select(c => (t.Id, Command: c)));
        Assert.Empty(commands.Where(c => !IsValid(c.Command)).Select(c => $"{c.Id} > {c.Command}"));

        static bool IsValid(string command) => command.Split(':', 2) switch
        {
            ["chat", var topic] => KnowledgeBase.Default.Find(topic.Split('/')[0]) is not null,
            ["ir", var page] => s_pages.Contains(page),
            ["config", var page] => page.Length > 0 && page.All(c => char.IsAsciiLetterLower(c) || c == '-'),
            _ => s_commands.Contains(command),
        };
    }

    [Fact]
    public void Texts_only_use_known_data() =>
        Assert.Empty(Topics.SelectMany(t => t.Parts.Values.SelectMany(p => p).SelectMany(ReplyText.Names).Where(n => !PcFacts.Names.Contains(n)).Select(n => $"{t.Id} > {n}")));

    /// <summary>A mesma frase em dois assuntos faria a resposta depender da ordem dos arquivos.</summary>
    [Fact]
    public void A_question_belongs_to_one_topic()
    {
        var repeated = Topics.SelectMany(t => t.Questions.Select(q => (t.Id, Text: KnowledgeBase.Default.Lexicon.Read(q).Text)))
            .GroupBy(q => q.Text, StringComparer.Ordinal)
            .Where(g => g.Select(q => q.Id).Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(g => $"{g.Key.Trim()}: {string.Join(", ", g.Select(q => q.Id).Distinct(StringComparer.Ordinal))}");
        Assert.Empty(repeated);
    }

    /// <summary>Frases que não estão na base: mede se ela entende jeitos novos de perguntar.</summary>
    [Fact]
    public void Understands_questions_it_never_saw()
    {
        var questions = Questions("perguntas-prova.txt").Select(l => l.Split(" = ", 2)).ToList();
        var missed = questions.Where(q => ClariBrain.Classify(q[1]) != q[0]).Select(q => q[1]).ToList();
        Assert.True(missed.Count <= questions.Count * 0.15, $"Errou {missed.Count} de {questions.Count}:\n{string.Join('\n', missed)}");
    }

    [Fact]
    public void Does_not_guess_about_other_subjects()
    {
        var questions = Questions("perguntas-fora.txt").ToList();
        var guessed = questions.Where(q => ClariBrain.Classify(q) is not null).ToList();
        Assert.True(guessed.Count <= questions.Count * 0.03, $"Respondeu {guessed.Count} de {questions.Count}:\n{string.Join('\n', guessed)}");
    }

    private static IEnumerable<string> Questions(string file) =>
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Assistant", file)).Where(l => l.Length > 0 && l[0] != '#');
}
