using System.Text.RegularExpressions;
using Clarion.Core.Startup;

namespace Clarion.Core.Security;

/// <summary>Um aviso da proteção. <paramref name="Page"/> é a página que abre no clique.</summary>
public sealed record ProtectionAlert(string Title, string Message, string Page);

/// <summary>
/// A vigia do Clarion: percebe quando o antivírus muda de situação e quando um programa novo passa a
/// abrir com o Windows. Só avisa, e uma vez por mudança.
/// </summary>
public sealed partial class ProtectionWatch
{
    private ProtectionState _lastAlerted = ProtectionState.Protected;

    /// <summary>Aviso para a nova situação, ou nulo se não há nada novo a dizer.</summary>
    public ProtectionAlert? OnState(ProtectionState state, string? threatFile = null)
    {
        if (state is ProtectionState.Unknown or ProtectionState.Paused or ProtectionState.TurnedOff)
        {
            return null; // não é uma mudança: só não dá para dizer agora
        }

        if (state == _lastAlerted)
        {
            return null;
        }

        _lastAlerted = state;
        return state switch
        {
            ProtectionState.ThreatFound => new(
                "O Defender encontrou uma ameaça",
                threatFile is null ? "Abra o Clarion para ver o que fazer." : $"{threatFile}. Não abra esse arquivo. Clique para ver o que fazer.",
                "protecao"),
            ProtectionState.AntivirusOff => new(
                "O antivírus está desligado",
                "Nada está olhando o que você abre. Clique para ver como ligar de novo.",
                "protecao"),
            ProtectionState.Outdated => new(
                "A lista de vírus está desatualizada",
                "Faz mais de 7 dias que o Defender não recebe novidades. Clique para ver.",
                "protecao"),
            _ => null,
        };
    }

    /// <summary>
    /// Compara o que abre com o Windows com o que já era conhecido. Na primeira vez (<paramref name="known"/>
    /// nulo) só guarda a lista, sem avisar.
    /// </summary>
    public static (IReadOnlyList<string> Known, IReadOnlyList<StartupEntry> Added) CompareStartup(
        IReadOnlyList<string>? known, IReadOnlyList<StartupEntry> current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (known is null)
        {
            return ([.. current.Select(KeyOf).Distinct(StringComparer.Ordinal)], []);
        }

        var seen = new HashSet<string>(known, StringComparer.Ordinal);
        var added = current.Where(entry => entry.IsEnabled && seen.Add(KeyOf(entry))).ToList();
        return (added.Count == 0 ? known : [.. known, .. added.Select(KeyOf)], added);
    }

    public static ProtectionAlert? StartupAlert(IReadOnlyList<StartupEntry> added)
    {
        ArgumentNullException.ThrowIfNull(added);
        return added.Count switch
        {
            0 => null,
            1 => new(
                $"{added[0].Name} passou a abrir com o Windows",
                "Foi você? Se não reconhecer, clique para ver e desligar.",
                "inicializacao"),
            _ => new(
                $"{added.Count} programas passaram a abrir com o Windows",
                $"{string.Join(", ", added.Take(3).Select(e => e.Name))}{(added.Count > 3 ? " e outros" : string.Empty)}. Clique para ver.",
                "inicializacao"),
        };
    }

    /// <summary>
    /// Identifica a entrada pelo lugar, nome e programa. Os números do caminho são ignorados, porque
    /// muitos programas mudam de pasta a cada atualização (ex.: app-1.0.9001).
    /// </summary>
    public static string KeyOf(StartupEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var path = Digits().Replace(entry.ExecutablePath ?? entry.Command, "#");
        return $"{entry.Source}|{entry.Name}|{path}".ToUpperInvariant();
    }

    [GeneratedRegex("[0-9]+")]
    private static partial Regex Digits();
}
