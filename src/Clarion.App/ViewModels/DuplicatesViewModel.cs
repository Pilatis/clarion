using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.DiskUsage;
using Clarion.Core.Duplicates;
using Clarion.Core.Formatting;

namespace Clarion.App.ViewModels;

/// <summary>Onde procurar duplicados.</summary>
public sealed record DuplicateLocation(string Label, string Detail, string Glyph, IReadOnlyList<string> Roots);

/// <summary>Uma cópia dentro de um grupo.</summary>
public sealed partial class DuplicateFileItem : ObservableObject
{
    public DuplicateFileItem(DuplicateGroupItem group, DuplicateFile file, string? blockedReason)
    {
        Group = group;
        File = file;
        BlockedReason = blockedReason;
    }

    public DuplicateGroupItem Group { get; }

    public DuplicateFile File { get; }

    public string? BlockedReason { get; }

    public string Name => Path.GetFileName(File.Path);

    public string Folder => Path.GetDirectoryName(File.Path) ?? File.Path;

    public string DateText => File.LastWriteTimeUtc.ToLocalTime().ToString("dd/MM/yyyy", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

    public FileKind Kind => FileKinds.Classify(File.Path);

    public bool CanOpen => FileActions.CanOpen(Kind);

    public string OpenText => FileActions.OpenText(Kind);

    /// <summary>Esta é a cópia que fica. Cada grupo tem sempre uma.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCheck), nameof(StateText))]
    public partial bool IsKeeper { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText))]
    public partial bool IsChecked { get; set; }

    /// <summary>Só dá para marcar uma cópia que não é a que fica e que não é protegida.</summary>
    public bool CanCheck => !IsKeeper && BlockedReason is null;

    public string StateText => IsKeeper ? "fica" : BlockedReason is not null ? "protegido" : IsChecked ? "vai para a Lixeira" : "fica também";
}

/// <summary>Um grupo de arquivos iguais.</summary>
public sealed partial class DuplicateGroupItem : ObservableObject
{
    private ImageSource? _thumbnail;
    private bool _thumbnailTried;

    public DuplicateGroupItem(DuplicateGroup group)
    {
        Group = group;
    }

    public DuplicateGroup Group { get; }

    public ObservableCollection<DuplicateFileItem> Files { get; } = [];

    public string Name => Files.Count > 0 ? Files.First(f => f.IsKeeper).Name : string.Empty;

    public string Glyph => LargeFileItem.GlyphFor(Group.Kind);

    public string KindName => FileKinds.DisplayName(Group.Kind);

    public string SizeText => ByteSize.Format(Group.Size);

    public string SummaryText => $"{Files.Count} cópias iguais · {SizeText} cada";

    public string WastedText => $"{ByteSize.Format(Group.Size * Math.Max(0, Files.Count - 1))} repetidos";

    public bool IsImage => Group.Kind == FileKind.Imagem;

    /// <summary>Miniatura das imagens, lida só quando aparece na tela.</summary>
    public ImageSource? Thumbnail
    {
        get
        {
            if (_thumbnailTried || !IsImage)
            {
                return _thumbnail;
            }

            _thumbnailTried = true;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                image.DecodePixelWidth = 96;
                image.UriSource = new Uri(Files[0].File.Path);
                image.EndInit();
                image.Freeze();
                _thumbnail = image;
            }
            catch (Exception error) when (error is IOException or NotSupportedException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
            {
                _thumbnail = null;
            }

            return _thumbnail;
        }
    }

    public bool HasThumbnail => Thumbnail is not null;

    public void Refresh()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(WastedText));
    }
}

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
    private readonly List<DuplicateGroupItem> _all = [];
    private CancellationTokenSource? _cancellation;
    private DuplicateReport? _report;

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

    public DuplicatesViewModel(DuplicateFinder finder, RemovalGuard guard, FileRecycler recycler, DialogService dialogs)
    {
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

    public ObservableCollection<DuplicateGroupItem> Groups { get; } = [];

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedText))]
    [NotifyCanExecuteChangedFor(nameof(RecycleSelectedCommand))]
    public partial long SelectedBytes { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedText))]
    public partial int SelectedCount { get; set; }

    public string SelectedText => SelectedCount == 0
        ? "Marque as cópias que quer tirar. A que fica nunca vai junto."
        : $"{SelectedCount} {(SelectedCount == 1 ? "cópia marcada" : "cópias marcadas")}  ·  {ByteSize.Format(SelectedBytes)}";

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

    private void RefreshList()
    {
        var kind = KindChoices.FirstOrDefault(k => k.IsSelected)?.Kind;
        var matches = _all.Where(g => kind is null || g.Group.Kind == kind).ToList();
        Groups.Clear();
        foreach (var group in matches.Take(MaxGroups))
        {
            Groups.Add(group);
        }

        ListNotice = matches.Count > MaxGroups
            ? $"Mostrando os {MaxGroups} grupos que mais ocupam espaço, de {matches.Count:N0}. Limpe estes e analise de novo para ver o resto."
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
    }

    /// <summary>"Manter esta": troca qual cópia fica no grupo.</summary>
    [RelayCommand]
    private static void Keep(DuplicateFileItem? item)
    {
        if (item is null || item.IsKeeper)
        {
            return;
        }

        foreach (var other in item.Group.Files)
        {
            var wasKeeper = other.IsKeeper;
            other.IsKeeper = ReferenceEquals(other, item);
            if (other.IsKeeper)
            {
                other.IsChecked = false;
            }
            else if (wasKeeper)
            {
                other.IsChecked = other.CanCheck;
            }
        }

        item.Group.Refresh();
    }

    /// <summary>Desmarca todas as cópias de um grupo (manter todas).</summary>
    [RelayCommand]
    private static void KeepAll(DuplicateGroupItem? group)
    {
        if (group is null)
        {
            return;
        }

        var anyChecked = group.Files.Any(f => f.IsChecked);
        foreach (var file in group.Files.Where(f => f.CanCheck))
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

    [RelayCommand(CanExecute = nameof(CanRecycle))]
    private void RecycleSelected()
    {
        var chosen = _all.SelectMany(g => g.Files).Where(f => f.IsChecked && f.CanCheck).ToList();
        if (chosen.Count == 0)
        {
            return;
        }

        var total = chosen.Sum(f => f.File.Size);
        var request = new ConfirmRequest(
            Title: $"Mandar {chosen.Count} {(chosen.Count == 1 ? "cópia" : "cópias")} para a Lixeira?",
            Message: $"São {ByteSize.Format(total)} em arquivos repetidos. Em cada grupo, uma cópia fica no lugar. Dá para restaurar pela Lixeira até você esvaziá-la.",
            Details: [.. chosen.Take(400).Select(f => $"{f.Name}  ·  {f.Folder}")],
            Warnings: chosen.Count > 400 ? [$"E mais {chosen.Count - 400} arquivos."] : [],
            ConfirmText: "Mandar para a Lixeira");
        if (!_dialogs.Confirm(request))
        {
            return;
        }

        var moved = 0;
        long movedBytes = 0;
        var failed = new List<string>();
        foreach (var item in chosen)
        {
            // Confere de novo na hora: a cópia que fica tem que continuar existindo, e o arquivo
            // não pode ter mudado de tamanho desde a análise.
            var keeper = item.Group.Files.FirstOrDefault(f => f.IsKeeper);
            var current = new FileInfo(item.File.Path);
            if (keeper is not null && System.IO.File.Exists(keeper.File.Path) && current.Exists && current.Length == item.File.Size
                && _guard.CanRemove(item.File.Path) && _recycler.SendToRecycleBin(item.File.Path))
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
            : $"{moved} foram para a Lixeira. {failed.Count} não puderam sair (em uso, mudaram ou sem permissão): {string.Join(", ", failed.Take(3))}{(failed.Count > 3 ? "..." : string.Empty)}";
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
        if (e.PropertyName == nameof(DuplicateFileItem.IsChecked))
        {
            RecountSelection();
        }
    }

    private void RecountSelection()
    {
        var chosen = _all.SelectMany(g => g.Files).Where(f => f.IsChecked && f.CanCheck).ToList();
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
