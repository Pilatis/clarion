using Clarion.Core.Assistant;

namespace Clarion.Core.Tests.Assistant;

/// <summary>As partes menores do motor: palavras, erros de digitação, textos com dados e leitura dos arquivos.</summary>
public class LanguageTests
{
    private static readonly Dictionary<string, string> s_facts = new() { ["ram"] = "16 GB DDR4" };

    [Theory]
    [InlineData("LEEENTO!!", "lento")]
    [InlineData("8gb de RAM", "8 gb de ram")]
    [InlineData("não dá", "nao da")]
    public void Splits_words(string text, string expected) => Assert.Equal(expected, string.Join(' ', Portuguese.Words(text)));

    [Theory]
    [InlineData("conputador travanod", "computador travando")]
    [InlineData("meu wi fi", "meu wifi")]
    [InlineData("pq meu note", "por que meu notebook")]
    public void Fixes_slang_and_typos(string text, string expected) => Assert.Equal(expected, KnowledgeBase.Default.Lexicon.Read(text).Text.Trim());

    [Theory]
    [InlineData("bolo")]
    [InlineData("tesla")]
    public void Keeps_words_of_other_subjects(string word) => Assert.Equal(word, KnowledgeBase.Default.Lexicon.Read(word).Text.Trim());

    [Theory]
    [InlineData("lento", "lento", 0)]
    [InlineData("lento", "lenot", 1)]
    [InlineData("lento", "leto", 1)]
    [InlineData("lento", "processador", 2)]
    public void Measures_typos(string a, string b, int distance) => Assert.Equal(distance, Portuguese.Distance(a, b, limit: 1));

    [Theory]
    [InlineData("Você tem {ram}.", "Você tem 16 GB DDR4.")]
    [InlineData("Seu vídeo é {video}. ?? Não consegui ler.", "Não consegui ler.")]
    [InlineData("Seu vídeo é {video}.", null)]
    public void Never_shows_a_missing_number(string template, string? expected) => Assert.Equal(expected, ReplyText.Fill(template, s_facts, new Random(1)));

    [Fact]
    public void A_broken_file_says_the_line()
    {
        var error = Assert.Throws<FormatException>(() => KnowledgeFile.Read("== a | A\ntom: brava", "teste.txt").ToList());
        Assert.Contains("teste.txt, linha 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Training_is_repeatable()
    {
        var phrase = KnowledgeBase.Default.Lexicon.Read("o disco está cheio");
        var examples = new[] { (phrase, 0), (KnowledgeBase.Default.Lexicon.Read("tela azul"), 1) };
        var first = new PhraseClassifier(examples, 2).Predict(phrase);
        Assert.Equal(first, new PhraseClassifier(examples, 2).Predict(phrase));
        Assert.True(first[0] > 0.9);
    }
}
