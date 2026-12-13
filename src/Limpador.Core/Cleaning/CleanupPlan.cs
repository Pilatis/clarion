namespace Limpador.Core.Cleaning;

/// <summary>
/// O que o usuário confirmou para limpar. Só categorias que podem ser limpas entram.
/// </summary>
public sealed class CleanupPlan
{
    private CleanupPlan(IReadOnlyList<CategoryScanResult> categories) => Categories = categories;

    public IReadOnlyList<CategoryScanResult> Categories { get; }

    public long TotalBytes => Categories.Sum(c => c.TotalBytes);

    public long ItemCount => Categories.Sum(c => c.ItemCount);

    public bool IsEmpty => Categories.Count == 0;

    public static CleanupPlan From(IEnumerable<CategoryScanResult> results, IEnumerable<string> selectedCategoryIds)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(selectedCategoryIds);

        var selected = new HashSet<string>(selectedCategoryIds, StringComparer.Ordinal);
        return new CleanupPlan([.. results.Where(r => selected.Contains(r.Category.Id) && r.CanClean)]);
    }
}
