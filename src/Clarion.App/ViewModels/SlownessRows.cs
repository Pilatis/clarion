using System.Windows.Media;
using Clarion.App.Controls;
using Clarion.Core.Slowness;

namespace Clarion.App.ViewModels;

/// <summary>O que a página "Por que meu PC está lento?" está mostrando.</summary>
public enum SlownessState
{
    Idle,
    Measuring,
    Done,
}

/// <summary>Um programa que pesa num motivo.</summary>
/// <param name="Fraction">Tamanho da barra, em relação ao primeiro da lista.</param>
public sealed record LoadRow(string DisplayName, ImageSource? Icon, string Load, double Fraction, int Index)
{
    public string Initial => DisplayName.Length > 0 ? DisplayName[..1].ToUpperInvariant() : "?";

    public bool HasIcon => Icon is not null;
}

/// <summary>Um motivo na tela, com os botões do que dá para fazer.</summary>
public sealed record ReasonCard(SlownessReason Reason, LineIconKind Icon, string Title, string Text, ProtectionTone Tone, IReadOnlyList<LoadRow> Programs, int Index)
{
    public string Badge => Reason.IsStrong ? "Pesa muito" : "Pesa um pouco";

    public ReasonFix? Fix => ReasonFix.For(Reason, Reason.Fix);

    public ReasonFix? OtherFix => ReasonFix.For(Reason, Reason.OtherFix);
}

/// <summary>Um botão que resolve um motivo.</summary>
public sealed record ReasonFix(SlownessReason Reason, SlownessFix Fix, string Text)
{
    public static ReasonFix? For(SlownessReason reason, SlownessFix fix)
    {
        var text = fix switch
        {
            SlownessFix.FreeMemory => "Liberar memória",
            SlownessFix.LowerPriority => "Diminuir a prioridade",
            SlownessFix.EndProgram => "Finalizar",
            SlownessFix.SeeProcesses => "Ver programas abertos",
            SlownessFix.CleanDisk => "Limpar o disco",
            SlownessFix.FindLargeFiles => "Achar arquivos pesados",
            SlownessFix.ChooseStartup => "Escolher o que abre",
            SlownessFix.BalancedPower => "Usar o plano Equilibrado",
            SlownessFix.TestConnection => "Testar a conexão",
            SlownessFix.RepairConnection => "Reparar a internet",
            SlownessFix.SeeHardware => "Ver a saúde do disco",
            _ => null,
        };
        return text is null ? null : new ReasonFix(reason, fix, text);
    }
}

/// <summary>O resultado de uma parte do PC.</summary>
public sealed record CheckTile(LineIconKind Icon, string Name, string Value, string Detail, ProtectionTone Tone, int Index);
