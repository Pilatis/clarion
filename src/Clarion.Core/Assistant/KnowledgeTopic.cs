namespace Clarion.Core.Assistant;

/// <summary>Um pedaço da resposta. Cada assunto tem os que fazem sentido para ele.</summary>
internal enum TopicPart
{
    Resposta,
    Passos,
    Porque,
    Cuidado,
    Persiste,
    Mais,
}

/// <summary>Um assunto que a Clari conhece: os jeitos de perguntar e os pedaços de texto da resposta.</summary>
internal sealed record KnowledgeTopic(string Id, string Title)
{
    public ClariTone Tone { get; init; } = ClariTone.Happy;

    /// <summary>Conversa fiada: perde para qualquer assunto de verdade na mesma frase.</summary>
    public bool IsSmallTalk { get; init; }

    public IReadOnlyList<string> Questions { get; init; } = [];

    /// <summary>Palavras ligadas ao assunto que não formam uma pergunta.</summary>
    public string Keywords { get; init; } = string.Empty;

    /// <summary>O comando do app que a pessoa quer quando pede em vez de perguntar.</summary>
    public string? Command { get; init; }

    public IReadOnlyList<ChatAction> Actions { get; init; } = [];

    public IReadOnlyList<string> Related { get; init; } = [];

    /// <summary>Cada pedaço é uma lista de falas, ainda com os espaços dos dados do PC.</summary>
    public IReadOnlyDictionary<TopicPart, IReadOnlyList<string>> Parts { get; init; } = new Dictionary<TopicPart, IReadOnlyList<string>>();

    public bool Has(TopicPart part) => Parts.ContainsKey(part);
}
