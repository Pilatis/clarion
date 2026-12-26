using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.Formatting;
using Clarion.Core.Programs;

namespace Clarion.App.ViewModels;

public enum ProgramSort
{
    Name,
    Size,
    Date,
}

/// <summary>Em que passo está a desinstalação de um programa.</summary>
public enum UninstallStage
{
    None,
    Waiting,
    Checking,
    Leftovers,
}

/// <summary>Uma linha da lista de programas instalados.</summary>
public sealed class InstalledProgramItem(InstalledProgram program, ImageSource? icon, bool isSelf)
{
    private static readonly CultureInfo s_ptBr = CultureInfo.GetCultureInfo("pt-BR");

    public InstalledProgram Program { get; } = program;

    public string Name => Program.Name;

    public string Publisher => Program.Publisher ?? "Fabricante não informado";

    public string? Version => Program.Version;

    public ImageSource? Icon { get; } = icon;

    public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "?";

    /// <summary>Para ordenar: sem tamanho informado vai para o fim.</summary>
    public long SizeBytes => Program.SizeBytes ?? -1;

    public string SizeText => Program.SizeBytes is { } size ? ByteSize.Format(size) : "—";

    public DateTime SortDate => Program.InstallDate?.ToDateTime(TimeOnly.MinValue) ?? DateTime.MinValue;

    public string DateText => Program.InstallDate?.ToString("dd/MM/yyyy", s_ptBr) ?? "—";

    public bool IsSelf { get; } = isSelf;

    public bool CanUninstall => !IsSelf;

    public string? Badge => IsSelf ? "este app" : null;

    public string UninstallTip => IsSelf
        ? "Para tirar o Clarion, use Configurações > Aplicativos do Windows."
        : Program.NeedsAdministrator
            ? "Abre o desinstalador do programa. O Windows vai pedir permissão de administrador."
            : "Abre o desinstalador do programa.";
}

/// <summary>Uma pasta que sobrou, com a caixa para escolher se vai para a Lixeira.</summary>
public sealed partial class LeftoverItem(Leftover leftover) : ObservableObject
{
    public Leftover Leftover { get; } = leftover;

    public string Path => Leftover.Path;

    public string Name => Clarion.Core.IO.PathGuard.FileName(Leftover.Path);

    public string SizeText => ByteSize.Format(Leftover.SizeBytes);

    public string Reason => Leftover.Reason;

    [ObservableProperty]
    public partial bool IsChecked { get; set; } = true;
}

/// <summary>
/// Desinstalador: lista os programas, abre o desinstalador de cada um (sempre depois de confirmar)
/// e, quando ele termina, mostra as pastas que ficaram para trás para mandar para a Lixeira.
/// </summary>
public sealed partial class ProgramsViewModel : ObservableObject
{
    private static readonly TimeSpan s_pollEvery = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_waitAfterExit = TimeSpan.FromMinutes(3);

    private readonly IInstalledPrograms _source;
    private readonly ProgramUninstaller _uninstaller;
    private readonly LeftoverFinder _finder;
    private readonly FileRecycler _recycler;
    private readonly DialogService _dialogs;
    private readonly AppIconService _icons;
    private CancellationTokenSource? _wait;
    private IReadOnlyList<InstalledProgram> _all = [];

    public ProgramsViewModel(
        IInstalledPrograms source,
        ProgramUninstaller uninstaller,
        LeftoverFinder finder,
        FileRecycler recycler,
        DialogService dialogs,
        AppIconService icons)
    {
        _source = source;
        _uninstaller = uninstaller;
        _finder = finder;
        _recycler = recycler;
        _dialogs = dialogs;
        _icons = icons;
        var view = CollectionViewSource.GetDefaultView(Items);
        view.Filter = Matches;
        ItemsView = view;
        ApplySort();
    }

    public ObservableCollection<InstalledProgramItem> Items { get; } = [];

    public ICollectionView ItemsView { get; }

    public ObservableCollection<LeftoverItem> Leftovers { get; } = [];

    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ProgramSort Sort { get; set; } = ProgramSort.Name;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaiting), nameof(IsChecking), nameof(HasLeftovers), nameof(IsBusy))]
    public partial UninstallStage Stage { get; set; }

    [ObservableProperty]
    public partial InstalledProgramItem? Current { get; set; }

    [ObservableProperty]
    public partial string LeftoverSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? StatusText { get; set; }

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    public bool IsWaiting => Stage == UninstallStage.Waiting;

    public bool IsChecking => Stage == UninstallStage.Checking;

    public bool HasLeftovers => Stage == UninstallStage.Leftovers;

    public bool IsBusy => Stage != UninstallStage.None;

    partial void OnSearchChanged(string value) => ItemsView.Refresh();

    partial void OnSortChanged(ProgramSort value) => ApplySort();

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsLoading || IsBusy)
        {
            return;
        }

        IsLoading = true;
        try
        {
            var loaded = await Task.Run(() =>
            {
                var programs = InstalledProgramReader.Read(_source.ReadKeys());
                return programs.Select(p => (Program: p, Icon: _icons.GetIcon(IconFile(p)))).ToList();
            });

            _all = [.. loaded.Select(l => l.Program)];
            Items.Clear();
            foreach (var (program, icon) in loaded)
            {
                Items.Add(new InstalledProgramItem(program, icon, IsSelf(program)));
            }

            UpdateSummary();
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task UninstallAsync(InstalledProgramItem? item)
    {
        if (item is null || !item.CanUninstall || IsBusy)
        {
            return;
        }

        var program = item.Program;
        var details = new List<string> { program.Name };
        if (program.Publisher is { } publisher)
        {
            details.Add($"Fabricante: {publisher}");
        }

        if (program.Version is { } version)
        {
            details.Add($"Versão: {version}");
        }

        var warnings = new List<string> { "Se o programa estiver aberto, feche antes. Eu não fecho nada sozinho." };
        if (program.NeedsAdministrator)
        {
            warnings.Add("O Windows vai pedir permissão de administrador.");
        }

        var confirmed = _dialogs.Confirm(new ConfirmRequest(
            $"Desinstalar {program.Name}?",
            "Vou abrir o desinstalador do próprio programa, o mesmo do Painel de Controle. Quando ele terminar, eu procuro as pastas que ficaram para trás e mostro antes de mexer em qualquer coisa.",
            details,
            warnings,
            "Desinstalar"));
        if (!confirmed)
        {
            return;
        }

        StatusText = null;
        Current = item;
        Stage = UninstallStage.Waiting;
        _wait = new CancellationTokenSource();
        try
        {
            var start = await _uninstaller.RunAsync(program, _wait.Token);
            if (start == UninstallStart.Cancelled)
            {
                Finish($"Tudo certo, {program.Name} continua instalado. A permissão de administrador foi negada.", error: false);
                return;
            }

            if (start == UninstallStart.Failed)
            {
                Finish($"Não consegui abrir o desinstalador de {program.Name}. Tente por Configurações > Aplicativos do Windows.", error: true);
                return;
            }

            if (!await WaitUntilGoneAsync(program, _wait.Token))
            {
                Finish($"{program.Name} continua instalado. Se o desinstalador foi fechado ou cancelado, nada mudou.", error: false);
                return;
            }

            Stage = UninstallStage.Checking;
            var remaining = await Task.Run(() => InstalledProgramReader.Read(_source.ReadKeys()));
            var leftovers = await Task.Run(() => _finder.Find(program, LeftoverRoots(), remaining));

            _all = remaining;
            Items.Remove(item);
            UpdateSummary();

            if (leftovers.Count == 0)
            {
                Finish($"{program.Name} foi desinstalado e não deixou nada para trás.", error: false);
                return;
            }

            Leftovers.Clear();
            foreach (var leftover in leftovers)
            {
                Leftovers.Add(new LeftoverItem(leftover));
            }

            LeftoverSummary = $"{program.Name} saiu, mas {(leftovers.Count == 1 ? "ficou 1 pasta" : $"ficaram {leftovers.Count} pastas")} com {ByteSize.Format(leftovers.Sum(l => l.SizeBytes))}.";
            Stage = UninstallStage.Leftovers;
        }
        finally
        {
            _wait?.Dispose();
            _wait = null;
        }
    }

    /// <summary>Para de esperar e confere agora se o programa saiu.</summary>
    [RelayCommand]
    private void StopWaiting() => _wait?.Cancel();

    [RelayCommand]
    private void RecycleLeftovers()
    {
        var chosen = Leftovers.Where(l => l.IsChecked).ToList();
        if (chosen.Count == 0)
        {
            SkipLeftovers();
            return;
        }

        var name = Current?.Name ?? "o programa";
        var confirmed = _dialogs.Confirm(new ConfirmRequest(
            chosen.Count == 1 ? "Mandar 1 pasta para a Lixeira?" : $"Mandar {chosen.Count} pastas para a Lixeira?",
            $"São sobras de {name}. Dá para restaurar pela Lixeira se precisar.",
            [.. chosen.Select(l => $"{l.Path}  ({l.SizeText})")],
            [],
            "Mandar para a Lixeira"));
        if (!confirmed)
        {
            return;
        }

        var moved = 0;
        long bytes = 0;
        var failed = 0;
        foreach (var leftover in chosen)
        {
            if (_recycler.SendFolderToRecycleBin(leftover.Path))
            {
                moved++;
                bytes += leftover.Leftover.SizeBytes;
            }
            else
            {
                failed++;
            }
        }

        var text = moved > 0
            ? $"{name} foi desinstalado e {(moved == 1 ? "1 pasta foi" : $"{moved} pastas foram")} para a Lixeira ({ByteSize.Format(bytes)})."
            : $"{name} foi desinstalado, mas as sobras continuam no lugar.";
        if (failed > 0)
        {
            text += $" {(failed == 1 ? "1 pasta não saiu" : $"{failed} pastas não saíram")}: pastas em Arquivos de Programas pedem o Clarion como administrador.";
        }

        Finish(text, error: failed > 0 && moved == 0);
    }

    [RelayCommand]
    private void SkipLeftovers() =>
        Finish($"{Current?.Name ?? "O programa"} foi desinstalado. As sobras ficaram como estavam.", error: false);

    [RelayCommand]
    private static void OpenFolder(object? target)
    {
        var path = target switch
        {
            LeftoverItem leftover => leftover.Path,
            InstalledProgramItem item => item.Program.InstallLocation,
            _ => null,
        };
        if (path is not null && Directory.Exists(path))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true })?.Dispose();
        }
    }

    [RelayCommand]
    private static void OpenWindowsSettings() =>
        Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true })?.Dispose();

    [RelayCommand]
    private void DismissStatus() => StatusText = null;

    private async Task<bool> WaitUntilGoneAsync(InstalledProgram program, CancellationToken token)
    {
        // Muitos desinstaladores abrem outra janela e fecham a primeira na hora; por isso espero o Registro mudar.
        var until = DateTime.UtcNow + s_waitAfterExit;
        while (DateTime.UtcNow < until && !token.IsCancellationRequested)
        {
            if (!await Task.Run(() => _source.StillInstalled(program), CancellationToken.None))
            {
                return true;
            }

            try
            {
                await Task.Delay(s_pollEvery, token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        return !await Task.Run(() => _source.StillInstalled(program), CancellationToken.None);
    }

    private void Finish(string text, bool error)
    {
        Stage = UninstallStage.None;
        Leftovers.Clear();
        Current = null;
        StatusText = null;
        StatusIsError = error;
        StatusText = text;
    }

    private void UpdateSummary()
    {
        var known = Items.Where(i => i.SizeBytes > 0).Sum(i => i.SizeBytes);
        Summary = $"{Items.Count} programas · {ByteSize.Format(known)} informados pelos programas";
    }

    private void ApplySort()
    {
        ItemsView.SortDescriptions.Clear();
        switch (Sort)
        {
            case ProgramSort.Size:
                ItemsView.SortDescriptions.Add(new SortDescription(nameof(InstalledProgramItem.SizeBytes), ListSortDirection.Descending));
                break;
            case ProgramSort.Date:
                ItemsView.SortDescriptions.Add(new SortDescription(nameof(InstalledProgramItem.SortDate), ListSortDirection.Descending));
                break;
            default:
                ItemsView.SortDescriptions.Add(new SortDescription(nameof(InstalledProgramItem.Name), ListSortDirection.Ascending));
                break;
        }
    }

    private bool Matches(object obj)
    {
        if (string.IsNullOrWhiteSpace(Search) || obj is not InstalledProgramItem item)
        {
            return true;
        }

        var text = Search.Trim();
        return item.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
            || (item.Program.Publisher?.Contains(text, StringComparison.CurrentCultureIgnoreCase) ?? false);
    }

    private static bool IsSelf(InstalledProgram program) =>
        string.Equals(program.Name, "Clarion", StringComparison.OrdinalIgnoreCase)
        || (program.InstallLocation is { } location
            && string.Equals(Path.GetFullPath(location).TrimEnd('\\'), AppContext.BaseDirectory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));

    private static string? IconFile(InstalledProgram program)
    {
        if (program.IconPath is { } icon && File.Exists(icon))
        {
            return icon;
        }

        var exe = Clarion.Core.Startup.CommandLine.ExtractExecutable(program.UninstallCommand);
        return exe is not null && File.Exists(exe) && !exe.EndsWith("msiexec.exe", StringComparison.OrdinalIgnoreCase) ? exe : null;
    }

    private static string[] LeftoverRoots()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            local,
            Path.Combine(local, "Programs"),
            Path.Combine(profile, "AppData", "LocalLow"),
        ];
    }
}
