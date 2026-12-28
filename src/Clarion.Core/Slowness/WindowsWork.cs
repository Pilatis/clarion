namespace Clarion.Core.Slowness;

/// <summary>Trabalhos do próprio Windows que pesam por um tempo e terminam sozinhos.</summary>
public static class WindowsWork
{
    private static readonly Dictionary<string, string> s_works = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MsMpEng"] = "O antivírus do Windows está verificando os arquivos",
        ["TiWorker"] = "O Windows está instalando atualizações",
        ["TrustedInstaller"] = "O Windows está instalando atualizações",
        ["MoUsoCoreWorker"] = "O Windows está procurando atualizações",
        ["SearchIndexer"] = "O Windows está organizando os arquivos para a busca",
        ["SearchProtocolHost"] = "O Windows está organizando os arquivos para a busca",
        ["CompatTelRunner"] = "O Windows está fazendo uma verificação de rotina",
        ["Defrag"] = "O Windows está otimizando o disco",
        ["svchost"] = "Os serviços do Windows estão trabalhando",
    };

    /// <summary>O que o Windows está fazendo quando este processo pesa. Nulo se não é um trabalho conhecido.</summary>
    public static string? Describe(string processName) => s_works.GetValueOrDefault(processName);
}
