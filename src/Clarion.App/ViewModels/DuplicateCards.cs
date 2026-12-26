using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Clarion.App.Services;
using Clarion.Core.DiskUsage;
using Clarion.Core.Duplicates;
using Clarion.Core.Formatting;
using Clarion.Core.IO;

namespace Clarion.App.ViewModels;

/// <summary>Uma cópia dentro de um grupo.</summary>
public sealed partial class DuplicateFileItem : ObservableObject
{
    public DuplicateFileItem(DuplicateGroupItem group, DuplicateFile file, string? blockedReason)
    {
        Group = group;
        File = file;
        BlockedReason = blockedReason;
        FolderKey = PathGuard.ParentOf(file.Path) ?? file.Path;
    }

    public DuplicateGroupItem Group { get; }

    public DuplicateFile File { get; }

    public string? BlockedReason { get; }

    /// <summary>Pasta no mesmo formato usado para juntar pastas repetidas.</summary>
    public string FolderKey { get; }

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

    public bool WillGo => IsChecked && CanCheck;

    public string StateText => IsKeeper ? "fica" : BlockedReason is not null ? "protegido" : IsChecked ? "vai para a Lixeira" : "fica também";
}

/// <summary>Um cartão da lista: um grupo solto ou uma pasta repetida inteira.</summary>
public abstract partial class DuplicateCard : ObservableObject
{
    public abstract IEnumerable<DuplicateFileItem> AllFiles { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RecycleText), nameof(CanRecycle))]
    public partial int SelectedCount { get; private set; }

    public bool CanRecycle => SelectedCount > 0;

    public string RecycleText => SelectedCount switch
    {
        0 => "Nada marcado",
        1 => "Mandar 1 cópia para a Lixeira",
        _ => $"Mandar {SelectedCount} cópias para a Lixeira",
    };

    /// <summary>Recalcula o botão do cartão depois que algo foi marcado ou desmarcado.</summary>
    public virtual void RefreshSelection() => SelectedCount = AllFiles.Count(f => f.WillGo);
}

/// <summary>Um grupo de arquivos iguais.</summary>
public sealed partial class DuplicateGroupItem : DuplicateCard
{
    private ImageSource? _thumbnail;
    private bool _thumbnailTried;

    public DuplicateGroupItem(DuplicateGroup group)
    {
        Group = group;
    }

    public DuplicateGroup Group { get; }

    public ObservableCollection<DuplicateFileItem> Files { get; } = [];

    /// <summary>A pasta repetida em que este grupo está, quando ele faz parte de uma.</summary>
    public DuplicateFolderItem? FolderCard { get; set; }

    /// <summary>O cartão que aparece na tela para este grupo.</summary>
    public DuplicateCard Card => FolderCard is null ? this : FolderCard;

    public override IEnumerable<DuplicateFileItem> AllFiles => Files;

    public string Name => Files.Count > 0 ? (Files.FirstOrDefault(f => f.IsKeeper) ?? Files[0]).Name : string.Empty;

    public string Glyph => LargeFileItem.GlyphFor(Group.Kind);

    public string KindName => FileKinds.DisplayName(Group.Kind);

    public string SizeText => ByteSize.Format(Group.Size);

    public string SummaryText => $"{Files.Count} cópias iguais · {SizeText} cada";

    public long Wasted => Group.Size * Math.Max(0, Files.Count - 1);

    public string WastedText => $"{ByteSize.Format(Wasted)} repetidos";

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

    /// <summary>Faz <paramref name="item"/> ser a cópia que fica; a antiga que ficava volta a ser marcável.</summary>
    public void MakeKeeper(DuplicateFileItem item)
    {
        if (item.IsKeeper || !Files.Contains(item))
        {
            return;
        }

        foreach (var other in Files)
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

        Refresh();
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(WastedText));
    }
}

/// <summary>Uma das pastas de uma pasta repetida.</summary>
public sealed partial class DuplicateFolderRow : ObservableObject
{
    public DuplicateFolderRow(DuplicateFolderItem owner, string path)
    {
        Owner = owner;
        Path = path;
    }

    public DuplicateFolderItem Owner { get; }

    public string Path { get; }

    public string Name => PathGuard.FileName(Path);

    /// <summary>As cópias que estão nesta pasta (uma por grupo).</summary>
    public IEnumerable<DuplicateFileItem> Files =>
        Owner.Groups.Select(g => g.Files.FirstOrDefault(f => string.Equals(f.FolderKey, Path, StringComparison.OrdinalIgnoreCase)))
            .OfType<DuplicateFileItem>();

    /// <summary>A pasta que fica: todas as cópias que ficam estão aqui.</summary>
    public bool IsKeeper => Files.All(f => f.IsKeeper);

    public bool CanCheck => Files.Any(f => f.CanCheck);

    /// <summary>Marcar a pasta marca todas as cópias dela (as protegidas e as que ficam não entram).</summary>
    public bool IsChecked
    {
        get
        {
            var checkable = Files.Where(f => f.CanCheck).ToList();
            return checkable.Count > 0 && checkable.All(f => f.IsChecked);
        }

        set
        {
            foreach (var file in Files.Where(f => f.CanCheck))
            {
                file.IsChecked = value;
            }

            Refresh();
        }
    }

    public int GoingCount => Files.Count(f => f.WillGo);

    public bool HasProtected => Files.Any(f => f.BlockedReason is not null);

    public string StateText
    {
        get
        {
            if (IsKeeper)
            {
                return "fica";
            }

            var going = GoingCount;
            var total = Files.Count();
            return going == 0 ? (CanCheck ? "fica também" : "protegida")
                : going == total ? "vai para a Lixeira"
                : $"{going} de {total} vão para a Lixeira";
        }
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsKeeper));
        OnPropertyChanged(nameof(CanCheck));
        OnPropertyChanged(nameof(IsChecked));
        OnPropertyChanged(nameof(StateText));
    }
}

/// <summary>Um arquivo na lista que abre dentro do cartão de pasta repetida.</summary>
public sealed record DuplicateFolderEntry(string Name, string SizeText, string Glyph);

/// <summary>
/// Vários arquivos repetidos sempre entre as mesmas pastas (uma pasta copiada inteira).
/// Aparece como um cartão só, com uma linha por pasta.
/// </summary>
public sealed partial class DuplicateFolderItem : DuplicateCard
{
    private const int MaxEntries = 400;

    public DuplicateFolderItem(IReadOnlyList<string> folders, IReadOnlyList<DuplicateGroupItem> groups)
    {
        Groups = groups;
        foreach (var group in groups)
        {
            group.FolderCard = this;
        }

        Folders = [.. folders.Select(f => new DuplicateFolderRow(this, f))];
    }

    public IReadOnlyList<DuplicateGroupItem> Groups { get; }

    public IReadOnlyList<DuplicateFolderRow> Folders { get; }

    public override IEnumerable<DuplicateFileItem> AllFiles => Groups.SelectMany(g => g.Files);

    public string Title
    {
        get
        {
            var names = Folders.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return names.Count == 1 ? $"Pasta repetida: {names[0]}" : $"Os mesmos arquivos em {Folders.Count} pastas";
        }
    }

    public long Wasted => Groups.Sum(g => g.Wasted);

    public string WastedText => $"{ByteSize.Format(Wasted)} repetidos";

    public string SummaryText =>
        $"{Groups.Count:N0} arquivos iguais em {Folders.Count} pastas  ·  {ByteSize.Format(Groups.Sum(g => g.Group.Size))} em cada pasta";

    public IReadOnlyList<DuplicateFolderEntry> Entries =>
        [.. Groups.Take(MaxEntries).Select(g => new DuplicateFolderEntry(g.Name, g.SizeText, g.Glyph))];

    public string? EntriesNotice => Groups.Count > MaxEntries ? $"E mais {Groups.Count - MaxEntries:N0} arquivos." : null;

    public string ExpandText => IsExpanded ? "Esconder arquivos" : $"Ver os {Groups.Count:N0} arquivos";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExpandText))]
    public partial bool IsExpanded { get; set; }

    /// <summary>A pasta inteira fica; as cópias das outras pastas podem ir.</summary>
    public void KeepFolder(DuplicateFolderRow row)
    {
        foreach (var file in row.Files)
        {
            file.Group.MakeKeeper(file);
        }

        RefreshSelection();
    }

    public override void RefreshSelection()
    {
        base.RefreshSelection();
        foreach (var row in Folders)
        {
            row.Refresh();
        }
    }
}
