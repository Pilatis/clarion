using Clarion.Core.Startup;

namespace Clarion.Core.Security;

/// <summary>O que a assinatura digital de um arquivo diz.</summary>
public enum SignatureState
{
    /// <summary>Não deu para conferir. Nunca conta contra o arquivo.</summary>
    Unknown,
    Trusted,

    /// <summary>Sem assinatura, ou de quem o Windows não conhece. É comum em programas pequenos.</summary>
    None,

    /// <summary>Tem assinatura, mas o arquivo mudou depois de assinado.</summary>
    Broken,
}

/// <summary>O que se sabe de um arquivo antes de decidir se vale perguntar sobre ele.</summary>
public sealed record FileFacts(
    string Path,
    SignatureState Signature,
    bool FromInternet = false,
    DateTimeOffset? Added = null,
    StartupEntry? Startup = null);

public enum RiskLevel
{
    /// <summary>Provavelmente é da pessoa, mas vale uma olhada.</summary>
    Check,

    /// <summary>Tem um sinal que programa comum não costuma ter.</summary>
    Suspicious,
}

/// <summary>Um item em que o Clarion ficou em dúvida. Nada é bloqueado: a pessoa decide.</summary>
public sealed record ReviewItem(string Path, RiskLevel Level, IReadOnlyList<string> Reasons, StartupEntry? Startup)
{
    public string FileName => Path[(Path.LastIndexOfAny(['\\', '/']) + 1)..];

    /// <summary>O programa é do Windows; a dúvida é o comando que ele recebe, e verificar o arquivo não diria nada.</summary>
    public bool IsScript => Startup is not null && RiskReview.IsScriptHost(Path);
}

/// <summary>
/// Decide o que vale perguntar. A regra é não incomodar por causa de programa bom: falta de
/// assinatura sozinha não basta, e o que tem assinatura válida passa.
/// </summary>
public static class RiskReview
{
    /// <summary>Um download só é assunto nos primeiros dias; depois a pessoa já sabe o que é.</summary>
    public static readonly TimeSpan NewFile = TimeSpan.FromDays(14);

    private static readonly HashSet<string> s_runnable = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".msi", ".scr", ".com", ".pif", ".bat", ".cmd", ".ps1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".hta",
    };

    private static readonly HashSet<string> s_documents = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".csv", ".jpg", ".jpeg", ".png", ".gif", ".mp3", ".mp4", ".avi", ".zip", ".rar",
    };

    private static readonly HashSet<string> s_scriptHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "powershell.exe", "pwsh.exe", "mshta.exe", "wscript.exe", "cscript.exe",
    };

    /// <summary>Tipos de arquivo que rodam ao abrir.</summary>
    public static bool IsRunnable(string path) => s_runnable.Contains(Extension(path));

    /// <summary>Programas do Windows que rodam scripts.</summary>
    public static bool IsScriptHost(string path) => s_scriptHosts.Contains(Name(path));

    /// <summary>O item para perguntar, ou nulo se não há motivo.</summary>
    public static ReviewItem? Evaluate(FileFacts file, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(file);
        var reasons = new List<string>();
        var level = RiskLevel.Check;
        void Suspicious(string reason)
        {
            reasons.Add(reason);
            level = RiskLevel.Suspicious;
        }

        if (HiddenExtension(file.Path) is { } fake)
        {
            Suspicious($"Finge ser {fake}, mas é um programa");
        }

        if (file.Signature == SignatureState.Broken)
        {
            Suspicious("Foi alterado depois de assinado pelo fabricante");
        }

        if (file.Startup is { IsEnabled: true } startup)
        {
            if (IsScriptHost(file.Path))
            {
                if (HidesScript(startup.Command))
                {
                    Suspicious("Roda um comando escondido junto com o Windows");
                }
                else
                {
                    reasons.Add("Roda um script junto com o Windows");
                }
            }
            else if (file.Signature == SignatureState.None && InFolder(file.Path, @"\Temp\"))
            {
                Suspicious("Abre com o Windows a partir de uma pasta temporária");
            }
            else if (file.Signature == SignatureState.None && InUserFolder(file.Path))
            {
                reasons.Add("Abre com o Windows e não tem assinatura do fabricante");
            }
        }

        if (file is { FromInternet: true, Signature: SignatureState.None, Added: { } added } && now - added <= NewFile && IsRunnable(file.Path))
        {
            reasons.Add($"Baixado da internet {Ago(now - added)}, sem assinatura do fabricante");
        }

        return reasons.Count == 0 ? null : new ReviewItem(file.Path, level, reasons, file.Startup);
    }

    /// <summary>
    /// Identifica o que a pessoa liberou. Leva o conteúdo junto: se o arquivo for trocado por outro no
    /// mesmo lugar, o Clarion pergunta de novo.
    /// </summary>
    public static string TrustKey(ReviewItem item, string contentHash)
    {
        ArgumentNullException.ThrowIfNull(item);
        return $"{item.Path.ToUpperInvariant()}|{contentHash}|{item.Startup?.Command}";
    }

    /// <summary>O caminho dentro de uma chave de <see cref="TrustKey"/>.</summary>
    public static string TrustedPath(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var end = key.IndexOf('|', StringComparison.Ordinal);
        return end < 0 ? key : key[..end];
    }

    /// <summary>Ex.: "fatura.pdf.exe" finge ser um PDF.</summary>
    private static string? HiddenExtension(string path)
    {
        if (!IsRunnable(path))
        {
            return null;
        }

        var name = Name(path);
        var inner = Extension(name[..^Extension(name).Length].TrimEnd());
        return s_documents.Contains(inner) ? $"um arquivo {inner[1..].ToUpperInvariant()}" : null;
    }

    private static bool HidesScript(string command) =>
        command.Contains("mshta", StringComparison.OrdinalIgnoreCase)
        || command.Contains(" -e ", StringComparison.OrdinalIgnoreCase)
        || command.Contains(" -enc", StringComparison.OrdinalIgnoreCase)
        || command.Contains("http://", StringComparison.OrdinalIgnoreCase)
        || command.Contains("https://", StringComparison.OrdinalIgnoreCase);

    // Lugares em que um programa consegue gravar sem pedir administrador.
    private static bool InUserFolder(string path) => InFolder(path, @"\Users\") || InFolder(path, @"\ProgramData\");

    private static bool InFolder(string path, string folder) => path.Contains(folder, StringComparison.OrdinalIgnoreCase);

    private static string Name(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    private static string Extension(string path)
    {
        var name = Name(path);
        var dot = name.LastIndexOf('.');
        return dot < 0 ? string.Empty : name[dot..];
    }

    private static string Ago(TimeSpan age) => (int)age.TotalDays switch
    {
        <= 0 => "hoje",
        1 => "há 1 dia",
        var days => $"há {days} dias",
    };
}
