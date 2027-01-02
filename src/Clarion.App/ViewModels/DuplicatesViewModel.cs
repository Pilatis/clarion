using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.DiskUsage;
using Clarion.Core.Duplicates;
using Clarion.Core.Formatting;
using Clarion.Core.IO;

namespace Clarion.App.ViewModels;

/// <summary>Onde procurar duplicados.</summary>
public sealed record DuplicateLocation(string Label, string Detail, string Glyph, IReadOnlyList<string> Roots);

/// <summary>
/// Arquivos duplicados: procura cópias idênticas (pelo conteúdo, não pelo nome), sugere qual
/// fica e marca as outras para a Lixeira. Nada sai sem confirmação, cada grupo sempre mantém
/// uma cópia e arquivos do Windows ou de programas ficam protegidos.
/// </summary>
public sealed partial class DuplicatesViewModel : ObservableObject
{
    private const int MaxGroups = 300;

    private readonly DuplicateFinder _finder;
    private readonly RemovalGuard _guard;
    private readonly FileRecycler _recycler;
    private readonly DialogService _dialogs;
    private readonly IFileSystem _fileSystem;
    private readonly List<DuplicateGroupItem> _all = [];
    private CancellationTokenSource? _cancellation;
    private DuplicateReport? _report;
    private readonly HashSet<DuplicateCard> _changed = [];
    private bool _recounting;

    private static readonly (FileKind? Kind, string Name)[] s_kinds =
    [
        (null, "Tudo"),
        (FileKind.Imagem, "Imagens"),
        (FileKind.Video, "Vídeos"),
        (FileKind.Audio, "Músicas"),
        (FileKind.Documento, "Documentos"),
        (FileKind.Compactado, "Compactados"),
        (FileKind.Instalador, "Instaladores"),
    ];

    public DuplicatesViewModel(DuplicateFinder finder, RemovalGuard guard, FileRecycler recycler, DialogService dialogs, IFileSystem fileSystem)
    {
        _fileSystem = fileSystem;
        _finder = finder;
        _guard = guard;
        _recycler = recycler;
        _dialogs = dialogs;
        Locations = BuildLocations();
        SelectedLocation = Locations[0];
    }

    public IReadOnlyList<DuplicateLocation> Locations { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand))]
    public partial DuplicateLocation? SelectedLocation { get; set; }

    /// <summary>Os cartões da lista: grupos soltos e pastas repetidas.</summary>
    public ObservableCollection<DuplicateCard> Cards { get; } = [];

    public ObservableCollection<KindChoice> KindChoices { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(HasReport), nameof(IsEmpty))]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand))]
    public partial bool IsScanning { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(HasReport), nameof(IsEmpty))]
    public partial bool Scanned { get; set; }

    public bool IsIdle => !IsScanning && !Scanned;

    public bool HasReport => !IsScanning && Scanned && _all.Count > 0;

    public bool IsEmpty => !IsScanning && Scanned && _all.Count == 0;

    [ObservableProperty]
    public partial double Percent { get; set; }

    [ObservableProperty]
    public partial bool HasPercent { get; set; }

    [ObservableProperty]
    public partial string PhaseText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SummaryTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? ListNotice { get; set; }

    /// <summary>Como a busca funciona e o que ficou de fora.</summary>
    [ObservableProperty]
    public partial string SafetyText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedText))]
    [NotifyCanExecuteChangedFor(nameof(RecycleSelectedCommand))]
    public partial long SelectedBytes { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedText), nameof(RecycleAllText))]
    public partial int SelectedCount { get; set; }

    public string SelectedText => SelectedCount == 0
        ? "Nenhuma cópia marcada. A que fica nunca vai junto."
        : $"{SelectedCount:N0} {(SelectedCount == 1 ? "cópia marcada" : "cópias marcadas")}  ·  {ByteSize.Format(SelectedBytes)}";

    public string RecycleAllText => SelectedCount switch
    {
        0 => "Mandar cópias para a Lixeira",
        1 => "Mandar 1 cópia para a Lixeira",
        _ => $"Mandar as {SelectedCount:N0} cópias para a Lixeira",
    };

    [ObservableProperty]
    public partial string? StatusText { get; set; }

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    private bool CanScan() => !IsScanning && SelectedLocation is not null;

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task ScanAsync()
    {
        if (SelectedLocation is not { } location)
        {
            return;
        }

        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;
        StatusText = null;
        Percent = 0;
        HasPercent = false;
        PhaseText = "Listando os arquivos...";
        DetailText = "Preparando...";
        IsScanning = true;

        var progress = new Progress<DuplicateScanProgress>(p =>
        {
            switch (p.Phase)
            {
                case DuplicatePhase.Listing:
                    HasPercent = false;
                    PhaseText = "Listando os arquivos...";
                    DetailText = $"{p.FilesSeen:N0} arquivos encontrados";
                    break;
                case DuplicatePhase.Sampling:
                    HasPercent = true;
                    Percent = 5 + (p.Total == 0 ? 0 : 35.0 * p.Done / p.Total);
                    PhaseText = "Comparando os de mesmo tamanho...";
                    DetailText = $"{p.Done:N0} de {p.Total:N0}  ·  {Path.GetFileName(p.Current)}";
                    break;
                case DuplicatePhase.Comparing:
                    HasPercent = true;
                    Percent = 40 + (p.Total == 0 ? 60 : 60.0 * p.Done / p.Total);
                    PhaseText = "Conferindo o conteúdo byte a byte...";
                    DetailText = $"{p.Done:N0} de {p.Total:N0}  ·  {Path.GetFileName(p.Current)}";
                    break;
            }
        });

        try
        {
            var report = await Task.Run(() => _finder.Find(location.Roots, 100 * 1024, progress, token), token);
            Load(report);
        }
        catch (OperationCanceledException)
        {
            // Cancelado: volta para o estado anterior.
        }
        finally
        {
            IsScanning = false;
            _cancellation.Dispose();
            _cancellation = null;
        }
    }

    [RelayCommand]
    private void Cancel() => _cancellation?.Cancel();

    private void Load(DuplicateReport report)
    {
        _report = report;
        foreach (var old in _all)
        {
            Detach(old);
        }

        _all.Clear();
        foreach (var group in report.Groups)
        {
            var item = new DuplicateGroupItem(group);
            var keeper = KeepRule.ChooseKeeper(group.Files);
            foreach (var file in group.Files.OrderByDescending(f => ReferenceEquals(f, keeper)))
            {
                var blocked = _guard.WhyBlocked(file.Path);
                var fileItem = new DuplicateFileItem(item, file, blocked) { IsKeeper = ReferenceEquals(file, keeper) };
                fileItem.IsChecked = fileItem.CanCheck;
                fileItem.PropertyChanged += OnFileChanged;
                item.Files.Add(fileItem);
            }

            _all.Add(item);
        }

        // Pasta repetida inteira: a cópia que fica sai toda da mesma pasta, para não deixar
        // metade dos arquivos em cada lugar.
        foreach (var (folders, groups) in DuplicateFolders.Cluster(_all, Paths))
        {
            if (groups.Count < 2)
            {
                continue;
            }

            var card = new DuplicateFolderItem(folders, groups);
            var keep = card.Folders.OrderByDescending(r => r.Files.Count(f => f.IsKeeper)).First();
            card.KeepFolder(keep);
        }

        Scanned = true;
        BuildKinds();
        RefreshList();
        UpdateSummary();
        RecountSelection();
        OnPropertyChanged(nameof(HasReport));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void BuildKinds()
    {
        KindChoices.Clear();
        var index = 0;
        foreach (var (kind, name) in s_kinds)
        {
            var groups = kind is null ? _all : _all.Where(g => g.Group.Kind == kind).ToList();
            if (kind is not null && groups.Count == 0)
            {
                continue;
            }

            KindChoices.Add(new KindChoice(kind, name, groups.Sum(g => g.Group.WastedBytes), index++) { IsSelected = kind is null });
        }
    }

    [RelayCommand]
    private void SelectKind(KindChoice? choice)
    {
        foreach (var k in KindChoices)
        {
            k.IsSelected = ReferenceEquals(k, choice);
        }

        RefreshList();
    }

    private static IReadOnlyList<string> Paths(DuplicateGroupItem group) => [.. group.Files.Select(f => f.File.Path)];

    private void RefreshList()
    {
        var kind = KindChoices.FirstOrDefault(k => k.IsSelected)?.Kind;
        var matches = _all.Where(g => kind is null || g.Group.Kind == kind).ToList();
        var cards = new List<DuplicateCard>();
        foreach (var (folders, groups) in DuplicateFolders.Cluster(matches, Paths))
        {
            if (groups.Count > 1)
            {
                cards.Add(new DuplicateFolderItem(folders, groups));
            }
            else
            {
                groups[0].FolderCard = null;
                cards.Add(groups[0]);
            }
        }

        // Os que mais liberam espaço primeiro
        cards = [.. cards.OrderByDescending(c => c is DuplicateFolderItem f ? f.Wasted : ((DuplicateGroupItem)c).Wasted)];
        Cards.Clear();
        foreach (var card in cards.Take(MaxGroups))
        {
            card.RefreshSelection();
            Cards.Add(card);
        }

        ListNotice = cards.Count > MaxGroups
            ? $"Mostrando os {MaxGroups} cartões que mais ocupam espaço, de {cards.Count:N0}. Limpe estes e analise de novo para ver o resto."
            : null;
    }

    private void UpdateSummary()
    {
        var wasted = _all.Sum(g => g.Group.Size * Math.Max(0, g.Files.Count - 1));
        var copies = _all.Sum(g => g.Files.Count - 1);
        SummaryTitle = _all.Count == 0 ? "Nenhum duplicado" : $"{ByteSize.Format(wasted)} em cópias repetidas";
        SummaryText = _all.Count == 0
            ? "Não achei nenhum arquivo repetido aqui."
            : $"{copies:N0} {(copies == 1 ? "cópia" : "cópias")} em {_all.Count:N0} {(_all.Count == 1 ? "grupo" : "grupos")}  ·  {_report?.FilesScanned ?? 0:N0} arquivos conferidos em {Duration.Elapsed(_report?.Elapsed ?? TimeSpan.Zero)}";
        var skipped = _report?.FilesProtected ?? 0;
        SafetyText = "Comparo o conteúdo byte a byte, não o nome. Arquivos do Windows, de programas, de jogos, de ferramentas de código e ocultos ficam de fora"
            + (skipped > 0 ? $" ({skipped:N0} nesta análise)." : ".");
    }

    /// <summary>"Manter esta": troca qual cópia fica no grupo.</summary>
    [RelayCommand]
    private static void Keep(DuplicateFileItem? item)
    {
        if (item is null)
        {
            return;
        }

        item.Group.MakeKeeper(item);
        item.Group.Card.RefreshSelection();
    }

    /// <summary>"Manter esta pasta": numa pasta repetida, todas as cópias desta pasta ficam.</summary>
    [RelayCommand]
    private static void KeepFolder(DuplicateFolderRow? row) => row?.Owner.KeepFolder(row);

    [RelayCommand]
    private static void OpenFolder(DuplicateFolderRow? row)
    {
        if (row is not null && Directory.Exists(row.Path))
        {
            ShellLauncher.Open(row.Path);
        }
    }

    /// <summary>Desmarca todas as cópias de um grupo (manter todas).</summary>
    [RelayCommand]
    private static void KeepAll(DuplicateCard? group)
    {
        if (group is null)
        {
            return;
        }

        var anyChecked = group.AllFiles.Any(f => f.WillGo);
        foreach (var file in group.AllFiles.Where(f => f.CanCheck))
        {
            file.IsChecked = !anyChecked;
        }
    }

    [RelayCommand]
    private void SelectAllCopies(bool select)
    {
        foreach (var file in _all.SelectMany(g => g.Files).Where(f => f.CanCheck))
        {
            file.IsChecked = select;
        }
    }

    [RelayCommand]
    private static void OpenFile(DuplicateFileItem? item)
    {
        if (item is not null)
        {
            FileActions.Open(item.File.Path, item.Kind);
        }
    }

    [RelayCommand]
    private static void ShowInFolder(DuplicateFileItem? item)
    {
        if (item is not null)
        {
            FileActions.ShowInFolder(item.File.Path);
        }
    }

    [RelayCommand]
    private static void CopyPath(DuplicateFileItem? item)
    {
        if (item is not null)
        {
            FileActions.CopyPath(item.File.Path);
        }
    }

    private bool CanRecycle() => SelectedBytes > 0;

    /// <summary>O botão do topo: todas as cópias marcadas, de todos os cartões.</summary>
    [RelayCommand(CanExecute = nameof(CanRecycle))]
    private Task RecycleSelectedAsync() => RecycleAsync([.. _all.SelectMany(g => g.Files).Where(f => f.WillGo)]);

    /// <summary>O botão de cada cartão: só as cópias marcadas dele.</summary>
    [RelayCommand]
    private Task RecycleCardAsync(DuplicateCard? card) =>
        card is null ? Task.CompletedTask : RecycleAsync([.. card.AllFiles.Where(f => f.WillGo)]);

    private async Task RecycleAsync(List<DuplicateFileItem> chosen)
    {
        if (chosen.Count == 0)
        {
            return;
        }

        var total = chosen.Sum(f => f.File.Size);
        var warnings = new List<string>();
        var folders = chosen.Select(f => f.FolderKey).Distinct(StringComparer.OrdinalIgnoreCase).Take(60).ToList();
        if (folders.Any(f => ProjectMarkers.LooksLikeProject(_fileSystem, f)))
        {
            warnings.Add("Algumas destas pastas parecem um projeto (código-fonte). Se a pasta inteira está repetida, tudo bem tirar a cópia. Se tirar só parte dos arquivos, aquela cópia do projeto fica incompleta.");
        }

        if (chosen.Count > 400)
        {
            warnings.Add($"E mais {chosen.Count - 400:N0} arquivos além dos listados.");
        }

        var request = new ConfirmRequest(
            Title: $"Mandar {chosen.Count:N0} {(chosen.Count == 1 ? "cópia" : "cópias")} para a Lixeira?",
            Message: $"São {ByteSize.Format(total)} em arquivos repetidos. Em cada grupo, uma cópia fica no lugar. Dá para restaurar pela Lixeira até você esvaziá-la.",
            Details: [.. chosen.Take(400).Select(f => $"{f.Name}  ·  {f.Folder}")],
            Warnings: warnings,
            ConfirmText: "Mandar para a Lixeira");
        if (!_dialogs.Confirm(request))
        {
            return;
        }

        var outcome = await SendAsync(chosen);
        var moved = 0;
        long movedBytes = 0;
        var failed = new List<string>();
        foreach (var (item, went) in chosen.Zip(outcome))
        {
            if (went)
            {
                moved++;
                movedBytes += item.File.Size;
                item.PropertyChanged -= OnFileChanged;
                item.Group.Files.Remove(item);
                item.Group.Refresh();
            }
            else
            {
                failed.Add(item.Name);
            }
        }

        // Grupos que ficaram com uma cópia só saem da lista
        foreach (var group in _all.Where(g => g.Files.Count < 2).ToList())
        {
            Detach(group);
            _all.Remove(group);
        }

        BuildKinds();
        RefreshList();
        UpdateSummary();
        RecountSelection();
        OnPropertyChanged(nameof(HasReport));
        OnPropertyChanged(nameof(IsEmpty));

        StatusText = null;
        StatusIsError = failed.Count > 0;
        StatusText = failed.Count == 0
            ? $"{moved} {(moved == 1 ? "cópia foi" : "cópias foram")} para a Lixeira ({ByteSize.Format(movedBytes)}). Esvazie a Lixeira na Limpeza para liberar o espaço."
            : outcome.Count < chosen.Count ? $"Você parou no meio: {moved} foram para a Lixeira ({ByteSize.Format(movedBytes)}) e o resto continua no lugar."
            : $"{moved} foram para a Lixeira. {failed.Count} não puderam sair (em uso, mudaram ou sem permissão): {string.Join(", ", failed.Take(3))}{(failed.Count > 3 ? "..." : string.Empty)}";
    }

    /// <summary>
    /// Manda um por um, fora da tela: milhares de cópias levam minutos e a janela não pode congelar.
    /// Usa o mesmo cartão de andamento da busca, com o botão de cancelar. Devolve se cada uma saiu,
    /// até onde chegou.
    /// </summary>
    private async Task<List<bool>> SendAsync(List<DuplicateFileItem> chosen)
    {
        var work = chosen.Select(item => (item.File, Keeper: item.Group.Files.FirstOrDefault(f => f.IsKeeper)?.File)).ToList();
        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;
        (Percent, HasPercent) = (0, true);
        PhaseText = "Mandando para a Lixeira...";
        DetailText = $"0 de {work.Count:N0}";
        StatusText = null;
        IsScanning = true;
        var progress = new Progress<int>(done =>
        {
            Percent = 100.0 * done / work.Count;
            DetailText = $"{done:N0} de {work.Count:N0}";
        });

        try
        {
            return await OffScreen.RunAsync("Clarion: Lixeira", ApartmentState.STA, () =>
            {
                var outcome = new List<bool>(work.Count);
                foreach (var (file, keeper) in work)
                {
                    if (token.IsCancellationRequested)
                    {
                        break;
                    }

                    // Confere de novo na hora: a cópia que fica tem que continuar igual à da análise,
                    // e a que sai também.
                    outcome.Add(keeper is not null && IsUnchanged(keeper) && IsUnchanged(file) && _guard.CanRemove(file.Path) && _recycler.SendToRecycleBin(file.Path));
                    if (outcome.Count % 10 == 0)
                    {
                        ((IProgress<int>)progress).Report(outcome.Count);
                    }
                }

                return outcome;
            });
        }
        finally
        {
            IsScanning = false;
            _cancellation.Dispose();
            _cancellation = null;
        }
    }

    private static bool IsUnchanged(DuplicateFile file)
    {
        var now = new FileInfo(file.Path);
        return now.Exists && now.Length == file.Size && now.LastWriteTimeUtc == file.LastWriteTimeUtc;
    }

    [RelayCommand]
    private void DismissStatus() => StatusText = null;

    private void Detach(DuplicateGroupItem group)
    {
        foreach (var file in group.Files)
        {
            file.PropertyChanged -= OnFileChanged;
        }
    }

    private void OnFileChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DuplicateFileItem.IsChecked) or nameof(DuplicateFileItem.IsKeeper) && sender is DuplicateFileItem file)
        {
            // Marcar uma pasta muda milhares de arquivos de uma vez: conta tudo uma vez só, no fim.
            _changed.Add(file.Group.Card);
            if (!_recounting)
            {
                _recounting = true;
                Dispatcher.CurrentDispatcher.BeginInvoke(Recount);
            }
        }
    }

    private void Recount()
    {
        _recounting = false;
        foreach (var card in _changed)
        {
            card.RefreshSelection();
        }

        _changed.Clear();
        RecountSelection();
    }

    private void RecountSelection()
    {
        var chosen = _all.SelectMany(g => g.Files).Where(f => f.WillGo).ToList();
        SelectedCount = chosen.Count;
        SelectedBytes = chosen.Sum(f => f.File.Size);
    }

    private static List<DuplicateLocation> BuildLocations()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var downloads = Path.Combine(home, "Downloads");
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var system = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        var mine = new[] { downloads, pictures, videos, music, documents, desktop }.Where(Directory.Exists).ToList();

        var list = new List<DuplicateLocation>
        {
            new("Minhas pastas", "Downloads, imagens, vídeos, músicas, documentos e área de trabalho", "\uE77B", mine),
        };
        void Add(string label, string detail, string glyph, string path)
        {
            if (Directory.Exists(path))
            {
                list.Add(new DuplicateLocation(label, detail, glyph, [path]));
            }
        }

        Add("Downloads", "onde mais aparecem cópias", "\uE896", downloads);
        Add("Imagens", "fotos repetidas", "\uEB9F", pictures);
        Add("Vídeos", "vídeos repetidos", "\uE714", videos);
        Add($"Disco {system.TrimEnd('\\')}", "o disco inteiro (demora mais)", "\uEDA2", system);
        return list;
    }
}
