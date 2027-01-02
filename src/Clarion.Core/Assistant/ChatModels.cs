namespace Clarion.Core.Assistant;

/// <summary>Como a Clari está quando responde (o app escolhe a expressão dela).</summary>
public enum ClariTone
{
    Happy,
    Pointing,
    Worried,
    Celebrating,
    Searching,
}

/// <summary>Um botão de ação que a Clari oferece. <c>chat:</c> continua a conversa; o resto é um comando do app.</summary>
public sealed record ChatAction(string Label, string CommandId)
{
    private const string ChatPrefix = "chat:";

    /// <summary>O assunto que o botão abre, ou nulo quando ele é um comando do app.</summary>
    public string? Topic => CommandId.StartsWith(ChatPrefix, StringComparison.Ordinal) ? CommandId[ChatPrefix.Length..] : null;

    public static ChatAction About(string label, string topic) => new(label, ChatPrefix + topic);
}

/// <summary>Uma resposta: uma ou mais falas e os botões que vêm junto.</summary>
/// <remarks><see cref="Run"/>: a pessoa pediu para fazer, então o app executa o comando depois da fala, sem outro clique.</remarks>
public sealed record ChatReply(IReadOnlyList<string> Messages, IReadOnlyList<ChatAction> Actions, ClariTone Tone = ClariTone.Happy, ChatAction? Run = null);

/// <summary>O que a Clari sabe do PC na hora de responder.</summary>
public sealed record ChatContext(
    int? HealthScore = null,
    double MemoryPercent = 0,
    long? DiskFreeBytes = null,
    long? DiskTotalBytes = null,
    long? ReclaimableBytes = null,
    int Hour = 12)
{
    /// <summary>A ficha do PC: o que as telas do Clarion já leram.</summary>
    public PcReading Pc { get; init; } = PcReading.Empty;

    public DateTime Now { get; init; } = DateTime.Now;

    /// <summary>Menos de 10% livre.</summary>
    public bool IsDiskLow => DiskFreeBytes is { } free && DiskTotalBytes is > 0 and { } total && (double)free / total < 0.1;

    public bool IsMemoryHigh => MemoryPercent >= 80;
}
