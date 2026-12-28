using System.IO;
using System.Net.Http;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.Formatting;
using Clarion.Core.Updates;

namespace Clarion.App.ViewModels;

/// <summary>Em que ponto está a atualização.</summary>
public enum UpdateStage
{
    Idle,
    Checking,
    UpToDate,
    Available,
    Downloading,
    Installing,
    Failed,
}

/// <summary>
/// Atualização do Clarion, em Configurações. Procura sozinho uma vez por dia (se a pessoa
/// deixar ligado) e avisa; baixar e instalar só acontece quando a pessoa confirma.
/// </summary>
public sealed partial class UpdateViewModel : ObservableObject
{
    private readonly UpdateService _updates;
    private readonly SettingsService _settings;
    private readonly DialogService _dialogs;
    private CancellationTokenSource? _cancel;

    public UpdateViewModel(UpdateService updates, SettingsService settings, DialogService dialogs)
    {
        _updates = updates;
        _settings = settings;
        _dialogs = dialogs;
        CheckAutomatically = settings.Current.CheckForUpdates;
    }

    /// <summary>Aviso de versão nova encontrada na procura automática.</summary>
    public event EventHandler<UpdateInfo>? Found;

    public string CurrentVersion => UpdateService.Current.ToString(3);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Detail), nameof(IsBusy), nameof(HasUpdate), nameof(CanCheck), nameof(ShowProgress))]
    [NotifyCanExecuteChangedFor(nameof(CheckNowCommand), nameof(InstallCommand))]
    public partial UpdateStage Stage { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Detail), nameof(HasUpdate), nameof(NotesText))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial UpdateInfo? Available { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Detail))]
    public partial double Progress { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Detail))]
    public partial string? Error { get; private set; }

    [ObservableProperty]
    public partial bool CheckAutomatically { get; set; }

    public bool IsBusy => Stage is UpdateStage.Checking or UpdateStage.Downloading or UpdateStage.Installing;

    public bool CanCheck => !IsBusy;

    public bool HasUpdate => Available is not null && (Stage == UpdateStage.Available || Stage == UpdateStage.Failed);

    public bool ShowProgress => Stage == UpdateStage.Downloading;

    public string Title => Stage switch
    {
        UpdateStage.Checking => "Procurando versão nova...",
        UpdateStage.Downloading => $"Baixando o Clarion {Available?.Version.ToString(3)}...",
        UpdateStage.Installing => "Abrindo o instalador...",
        UpdateStage.Available => $"Versão {Available?.Version.ToString(3)} disponível",
        UpdateStage.UpToDate => "Você está na versão mais nova",
        UpdateStage.Failed => "Não deu para atualizar agora",
        _ => "Atualizações",
    };

    public string Detail => Stage switch
    {
        UpdateStage.Checking => "Conferindo as versões publicadas no GitHub.",
        UpdateStage.Downloading => $"{Progress * 100:0}%  ·  {ByteSize.Format((long)(Progress * (Available?.Size ?? 0)))} de {ByteSize.Format(Available?.Size ?? 0)}",
        UpdateStage.Installing => "O Clarion fecha, atualiza e abre de novo sozinho.",
        UpdateStage.Available => "Baixo do GitHub, confiro a impressão digital do arquivo e instalo. Suas preferências e o histórico continuam.",
        UpdateStage.UpToDate => $"Versão {CurrentVersion}. Procuro de novo amanhã" + (CheckAutomatically ? "." : " se você ligar a procura automática."),
        UpdateStage.Failed => Error ?? "Tente de novo daqui a pouco.",
        _ => $"Versão {CurrentVersion}. As versões novas saem no GitHub do Clarion.",
    };

    public string? NotesText => string.IsNullOrWhiteSpace(Available?.Notes) ? null : Available!.Notes;

    /// <summary>Procura sozinha, sem mostrar erro (sem internet, tenta depois).</summary>
    public async Task CheckInBackgroundAsync()
    {
        var current = _settings.Current;
        if (!current.CheckForUpdates || IsBusy || !UpdateCheck.IsDue(current.LastUpdateCheck, DateTime.Now))
        {
            return;
        }

        var found = await RunCheckAsync(quiet: true);
        if (found is not null && current.NotifiedUpdate != found.Version.ToString(3))
        {
            _settings.Update(s => s with { NotifiedUpdate = found.Version.ToString(3) });
            Found?.Invoke(this, found);
        }
    }

    private bool CanCheckNow() => CanCheck;

    [RelayCommand(CanExecute = nameof(CanCheckNow))]
    private async Task CheckNowAsync() => await RunCheckAsync(quiet: false);

    private async Task<UpdateInfo?> RunCheckAsync(bool quiet)
    {
        var previous = Stage;
        Stage = UpdateStage.Checking;
        Error = null;
        try
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var found = await _updates.CheckAsync(cancel.Token);
            _settings.Update(s => s with { LastUpdateCheck = DateTime.Now });
            Available = found;
            Stage = found is null ? UpdateStage.UpToDate : UpdateStage.Available;
            return found;
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            if (quiet)
            {
                Stage = previous == UpdateStage.Checking ? UpdateStage.Idle : previous;
            }
            else
            {
                Error = "Não consegui falar com o GitHub. Confira a internet e tente de novo.";
                Stage = UpdateStage.Failed;
            }

            return null;
        }
    }

    private bool CanInstall() => Available is not null && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private async Task InstallAsync()
    {
        if (Available is not { } update)
        {
            return;
        }

        var notes = update.Notes.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(12).ToList();
        var ok = _dialogs.Confirm(new ConfirmRequest(
            Title: $"Atualizar para a versão {update.Version.ToString(3)}?",
            Message: $"Vou baixar {ByteSize.Format(update.Size)} do GitHub, conferir se o arquivo é exatamente o publicado e instalar. O Clarion fecha e abre de novo sozinho, com suas preferências e o histórico.",
            Details: notes,
            Warnings: [],
            ConfirmText: "Atualizar agora"));
        if (!ok)
        {
            return;
        }

        _cancel = new CancellationTokenSource();
        Progress = 0;
        Stage = UpdateStage.Downloading;
        try
        {
            var path = await _updates.DownloadAsync(update, new Progress<double>(p => Progress = p), _cancel.Token);
            Stage = UpdateStage.Installing;
            await Task.Delay(600);
            UpdateService.LaunchInstaller(path, update.Sha256);
            App.ExitRequested = true;
            Application.Current.Shutdown();
        }
        catch (OperationCanceledException)
        {
            Stage = UpdateStage.Available;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            Error = error is HttpRequestException ? "O download parou no meio. Confira a internet e tente de novo." : error.Message;
            Stage = UpdateStage.Failed;
        }
        finally
        {
            _cancel?.Dispose();
            _cancel = null;
        }
    }

    [RelayCommand]
    private void CancelDownload() => _cancel?.Cancel();

    [RelayCommand]
    private void OpenReleasePage()
    {
        if (Available is { } update)
        {
            ShellLauncher.Open(update.PageUrl.ToString());
        }
    }

    partial void OnCheckAutomaticallyChanged(bool value)
    {
        _settings.Update(s => s with { CheckForUpdates = value });
        OnPropertyChanged(nameof(Detail));
    }
}
