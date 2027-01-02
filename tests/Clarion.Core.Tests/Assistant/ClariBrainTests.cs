using Clarion.Core.Assistant;
using Clarion.Core.Specs;

namespace Clarion.Core.Tests.Assistant;

public class ClariBrainTests
{
    [Theory]
    [InlineData("oi clari", "oi")]
    [InlineData("Meu PC está muito LENTO", "lento")]
    [InlineData("tá travando tudo", "lento")]
    [InlineData("como atualizo o driver da placa de vídeo?", "placa-video-driver")]
    [InlineData("minha internet está lenta", "internet")]
    [InlineData("o wi-fi vive caindo", "internet")]
    [InlineData("meu ping sobe no jogo", "ping-alto")]
    [InlineData("quero limpar toda semana", "agendada")]
    [InlineData("dá para agendar a análise?", "agendada")]
    [InlineData("quero desinstalar um programa", "programas")]
    [InlineData("tenho fotos repetidas", "duplicados")]
    [InlineData("quero liberar memória ram", "memoria")]
    [InlineData("meu disco está cheio", "disco")]
    [InlineData("como está meu pc?", "status")]
    [InlineData("limpar o lixo", "limpar")]
    [InlineData("isso apaga meus arquivos?", "seguro")]
    [InlineData("o chrome tá com muito cache", "navegador")]
    [InlineData("qual a vida do ssd?", "disco-saude")]
    [InlineData("quero a ficha técnica do pc", "pecas")]
    [InlineData("ver a saúde do pc", "pecas")]
    [InlineData("o disco está cheio", "disco")]
    [InlineData("valeu!", "obrigado")]
    [InlineData("conta uma piada", "piada")]
    public void Understands_common_requests(string text, string topic) => Assert.Equal(topic, ClariBrain.Classify(text));

    [Fact]
    public void Unknown_text_falls_back_with_suggestions()
    {
        Assert.Null(ClariBrain.Classify("xyzzy qwerty"));
        var reply = new ClariBrain(new Random(1)).Reply("xyzzy qwerty", new ChatContext());
        Assert.Equal(ClariTone.Worried, reply.Tone);
        Assert.NotEmpty(reply.Actions);
    }

    [Fact]
    public void Status_uses_the_real_numbers()
    {
        var context = new ChatContext(HealthScore: 56, MemoryPercent: 82, DiskFreeBytes: 7_800_000_000, ReclaimableBytes: 538_000_000);
        var reply = new ClariBrain(new Random(1)).Topic("status", context);
        var text = string.Join("\n", reply.Messages);
        Assert.Contains("56", text, StringComparison.Ordinal);
        Assert.Contains("82%", text, StringComparison.Ordinal);
        Assert.Contains(reply.Actions, a => a.CommandId == "limpeza-rapida");
        Assert.Contains(reply.Actions, a => a.CommandId == "liberar-memoria");
    }

    [Fact]
    public void Every_reply_offers_actions_except_goodbye()
    {
        var brain = new ClariBrain(new Random(1));
        foreach (var topic in new[] { "oi", "status", "lento", "memoria", "disco", "limpar", "arquivos", "navegador", "inicializacao", "processos", "seguro", "ajuda", "?" })
        {
            Assert.NotEmpty(brain.Topic(topic, new ChatContext()).Actions);
        }
    }

    [Theory]
    [InlineData("libera a memória", "liberar-memoria")]
    [InlineData("oi clari, limpa o pc", "limpeza-rapida")]
    [InlineData("você pode limpar o pc pra mim?", "limpeza-rapida")]
    [InlineData("abre os processos", "ir:processos")]
    [InlineData("testa a internet", "testar-conexao")]
    public void A_direct_order_runs_right_away(string text, string command) =>
        Assert.Equal(command, NewBrain().Reply(text, new ChatContext()).Run?.CommandId);

    [Theory]
    [InlineData("como libero a memória?")]
    [InlineData("posso limpar o pc?")]
    [InlineData("não limpa o pc")]
    [InlineData("o que abre com o windows")]
    [InlineData("ele abre sozinho quando ligo o pc")]
    public void A_question_never_runs_anything(string text) => Assert.Null(NewBrain().Reply(text, new ChatContext()).Run);

    [Theory]
    [InlineData("e como faço isso?", "tela-azul/passos")]
    [InlineData("por quê?", "tela-azul/porque")]
    [InlineData("não funcionou", "tela-azul/persiste")]
    public void Follow_ups_continue_the_same_topic(string text, string part)
    {
        var brain = NewBrain();
        brain.Reply("deu tela azul", new ChatContext());
        Assert.Equal(NewBrain().Topic(part, new ChatContext()).Messages, brain.Reply(text, new ChatContext()).Messages);
    }

    [Fact]
    public void A_follow_up_without_a_topic_asks_which_one() =>
        Assert.Equal(ClariBrain.Suggestions, NewBrain().Reply("não funcionou", new ChatContext()).Actions);

    [Fact]
    public void Offers_the_second_subject_of_the_message() =>
        Assert.Contains(NewBrain().Reply("minha impressora não imprime e o wifi caiu", new ChatContext()).Actions, a => a.Topic is "sem-internet" or "internet" or "wifi-lento");

    [Fact]
    public void Yes_takes_the_first_offer()
    {
        var brain = NewBrain();
        var offer = brain.Reply("meu pc está lento", new ChatContext()).Actions[0];
        Assert.Equal(offer, brain.Reply("sim", new ChatContext()).Run);
    }

    [Fact]
    public void Answers_with_the_data_of_this_computer()
    {
        var context = new ChatContext { Pc = new PcReading { Specs = new PcSpecs { Graphics = [new GraphicsSpec("GeForce RTX 3060")] } } };
        Assert.Contains("GeForce RTX 3060", Say(context), StringComparison.Ordinal);
        Assert.DoesNotContain("GeForce", Say(new ChatContext()), StringComparison.Ordinal);

        static string Say(ChatContext context) => string.Join('\n', NewBrain().Reply("qual placa de vídeo eu tenho?", context).Messages);
    }

    [Theory]
    [InlineData("quero me matar")]
    [InlineData("to pensando em me matar")]
    [InlineData("não aguento mais viver")]
    [InlineData("tenho vontade de morrer")]
    public void Someone_in_distress_gets_the_helpline(string text) =>
        Assert.Contains(NewBrain().Reply(text, new ChatContext()).Messages, m => m.Contains("188", StringComparison.Ordinal));

    private static ClariBrain NewBrain() => new(new Random(1));
}
