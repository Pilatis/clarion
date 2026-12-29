using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.Hardware;
using Clarion.Core.Platform;

namespace Clarion.App.ViewModels;

/// <summary>O driver que lê a temperatura do processador: instalar quando falta e remover.</summary>
public sealed partial class HardwareViewModel
{
    private const string ActivateHeatText = "Ativar temperatura";
    private const string RemoveDriverText = "Remover o driver";

    /// <summary>O driver está sendo instalado ou removido.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChangeDriverCommand))]
    public partial bool IsDriverBusy { get; set; }

    private bool CanChangeDriver => !IsDriverBusy;

    /// <summary>O botão da linha do processador: ativa quando falta o driver e remove quando ele é do Clarion.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeDriver))]
    private Task ChangeDriverAsync() => _snapshot.Processor switch
    {
        { Heat: ProcessorHeatState.DriverMissing } => InstallDriverAsync(),
        { CanRemoveDriver: true } => RemoveDriverAsync(),
        _ => Task.CompletedTask,
    };

    private static string HeatAction(ProcessorStatus? processor) => processor switch
    {
        { Heat: ProcessorHeatState.DriverMissing } => ActivateHeatText,
        { CanRemoveDriver: true, Heat: not ProcessorHeatState.NeedsAdministrator } => RemoveDriverText,
        _ => string.Empty,
    };

    private Task InstallDriverAsync()
    {
        var request = new ConfirmRequest(
            "Ativar a temperatura do processador?",
            "O Windows não entrega esse número sozinho. Para ler o sensor, o Clarion instala o PawnIO, um driver gratuito e de código aberto.",
            ["Fica no Windows como PawnIO, em Aplicativos instalados", "Dá para remover aqui mesmo, quando você quiser"],
            ["O anti-cheat FACEIT já bloqueou versões antigas deste driver. Se um jogo reclamar, remova por aqui."],
            ActivateHeatText);
        return ChangeAsync(request, _heat.InstallDriver, "Pronto. A temperatura do processador já aparece aqui.");
    }

    private Task RemoveDriverAsync()
    {
        var request = new ConfirmRequest(
            "Remover o driver da temperatura?",
            "O PawnIO sai deste PC e a temperatura do processador deixa de aparecer. O resto da Saúde do PC continua igual.",
            [],
            ["Outros programas de temperatura ou de ventoinhas podem usar o mesmo driver."],
            RemoveDriverText);
        return ChangeAsync(request, _heat.RemoveDriver, "Driver removido.");
    }

    private async Task ChangeAsync(ConfirmRequest request, Func<DriverOutcome> change, string done)
    {
        if (!_dialogs.Confirm(request))
        {
            return;
        }

        IsDriverBusy = true;
        try
        {
            var outcome = await Task.Run(change);
            await _monitor.RefreshAsync();
            Render(_monitor.Current);
            RenderSpecs();
            var (text, failed) = outcome switch
            {
                DriverOutcome.Done => _snapshot.Processor?.Heat switch
                {
                    ProcessorHeatState.Silent => ("O driver está instalado, mas este processador não informa a temperatura.", false),
                    ProcessorHeatState.DriverStopped => ("O driver está instalado. Reinicie o PC para ele começar.", false),
                    _ => (done, false),
                },
                DriverOutcome.NeedsRestart => ("Quase pronto. Reinicie o PC para o Windows terminar.", false),
                DriverOutcome.Missing => ("Não encontrei o arquivo do driver. Instale o Clarion de novo para trazê-lo de volta.", true),
                _ => ("O Windows não deixou mexer no driver. Tente de novo com o Clarion aberto como administrador.", true),
            };
            Say(text, failed);
        }
        finally
        {
            IsDriverBusy = false;
        }
    }
}
