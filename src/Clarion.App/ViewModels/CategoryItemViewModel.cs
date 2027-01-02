using CommunityToolkit.Mvvm.ComponentModel;
using Clarion.Core.Cleaning;
using Clarion.Core.Formatting;

namespace Clarion.App.ViewModels;

/// <summary>Uma linha da lista de limpeza.</summary>
public sealed partial class CategoryItemViewModel : ObservableObject
{
    public CategoryItemViewModel(CategoryScanResult result, bool selected)
    {
        Result = result;
        IsSelected = selected && result.CanClean;
    }

    public CategoryScanResult Result { get; }

    public CleanupCategory Category => Result.Category;

    public string Id => Category.Id;

    public string Name => Category.Name;

    public string Description => Category.Description;

    public string? Warning => Category.Warning;

    public string GroupName => Category.Group switch
    {
        CategoryGroup.Windows => "Windows",
        CategoryGroup.Navegadores => "Navegadores",
        CategoryGroup.Programas => "Programas",
        CategoryGroup.Programacao => "Programação",
        _ => "Sistema",
    };

    public long Bytes => Result.TotalBytes;

    public string SizeText => Result.ItemCount == 0 ? "Nada para limpar" : ByteSize.Format(Result.TotalBytes);

    public string ItemsText => Result.ItemCount switch
    {
        0 => string.Empty,
        1 => "1 item",
        var n => $"{n:N0} itens",
    };

    public bool IsAvailable => Result.CanClean;

    public bool IsEmpty => Result.ItemCount == 0;

    public bool NeedsElevation => Result.NeedsElevation;

    /// <summary>Texto como "Feche o chrome para limpar".</summary>
    public string? BlockedText => Result.RunningBlockers.Count == 0
        ? null
        : $"Feche o {Category.ApplicationName ?? Result.RunningBlockers[0]} para limpar";

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Em que ponto da limpeza esta categoria está (usado pela animação).</summary>
    [ObservableProperty]
    public partial CleanPhase Phase { get; set; }
}

public enum CleanPhase
{
    None,
    Waiting,
    Cleaning,
    Done,
}
