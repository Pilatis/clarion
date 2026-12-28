using Clarion.Core.Assistant;

namespace Clarion.Core.Tests;

public class ClariBrainTests
{
    [Theory]
    [InlineData("oi clari", "oi")]
    [InlineData("Meu PC está muito LENTO", "lento")]
    [InlineData("tá travando tudo", "lento")]
    [InlineData("como atualizo o driver da placa de vídeo?", "drivers")]
    [InlineData("minha internet está lenta", "internet")]
    [InlineData("o wi-fi vive caindo", "internet")]
    [InlineData("meu ping sobe no jogo", "internet")]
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
    [InlineData("qual a vida do ssd?", "pecas")]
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
}
