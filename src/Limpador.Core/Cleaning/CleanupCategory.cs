namespace Limpador.Core.Cleaning;

/// <summary>Uma categoria de lixo que o usuário pode marcar para limpar.</summary>
public sealed record CleanupCategory
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Description { get; init; }

    public required CategoryGroup Group { get; init; }

    public bool SelectedByDefault { get; init; }

    public bool RequiresAdministrator { get; init; }

    /// <summary>Aviso exibido quando o usuário marca a categoria (ex.: "você será deslogado").</summary>
    public string? Warning { get; init; }

    /// <summary>Nome do programa a que a categoria pertence (ex.: "Google Chrome").</summary>
    public string? ApplicationName { get; init; }

    /// <summary>Processos que precisam estar fechados para limpar (ex.: "chrome").</summary>
    public IReadOnlyList<string> BlockingProcesses { get; init; } = [];

    public IReadOnlyList<ScanTarget> Targets { get; init; } = [];
}
