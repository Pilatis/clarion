using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.Specs;
using Microsoft.Win32;

namespace Clarion.App.ViewModels;

/// <summary>A aba Configuração, com as peças em volta da placa-mãe, e a ficha técnica.</summary>
public sealed partial class HardwareViewModel
{
    private const int DisksOnBoard = 2;
    private const int MostSticks = 8;

    private PcSpecs? _specs;
    private IReadOnlyList<SpecPart> _parts = [];
    private string? _selectedId;

    [ObservableProperty]
    public partial bool HasSpecs { get; set; }

    // ---------- No desenho da placa ----------

    [ObservableProperty]
    public partial SpecCard? BoardProcessor { get; set; }

    [ObservableProperty]
    public partial SpecCard? BoardMemory { get; set; }

    [ObservableProperty]
    public partial SpecCard? BoardGraphics { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<SpecCard> BoardDisks { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<MemoryStick> Sticks { get; set; } = [];

    [ObservableProperty]
    public partial string MemoryTotal { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MemorySlots { get; set; } = string.Empty;

    /// <summary>As peças que não cabem no desenho, em cartões embaixo dele.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SpecCard> OtherParts { get; set; } = [];

    [ObservableProperty]
    public partial SpecCard? SelectedPart { get; set; }

    [RelayCommand]
    private void SelectPart(SpecCard? card)
    {
        if (card is null)
        {
            return;
        }

        _selectedId = card.Part.Id;
        if (SelectedPart is { } old)
        {
            old.IsSelected = false;
        }

        card.IsSelected = true;
        SelectedPart = card;
    }

    private async Task LoadSpecsAsync(bool again = false)
    {
        _specs = await _monitor.GetSpecsAsync(again);
        RenderSpecs();
    }

    private void RenderSpecs()
    {
        if (_specs is null)
        {
            return;
        }

        var parts = SpecBuilder.Build(_specs, _snapshot);
        if (HasSpecs && Same(parts, _parts))
        {
            return; // nada mudou: não pisca nem perde o foco do teclado
        }

        _parts = parts;
        var cards = parts.Select(p => new SpecCard(p)).ToList();
        BoardProcessor = cards.Find(c => c.Part.Kind == SpecKind.Processor);
        BoardMemory = cards.Find(c => c.Part.Kind == SpecKind.Memory);
        BoardGraphics = MainGraphics(cards, _specs);
        BoardDisks = [.. cards.Where(c => c.Part.Kind == SpecKind.Disk).Take(DisksOnBoard)];
        OtherParts = [.. cards.Where(c => c != BoardProcessor && c != BoardMemory && c != BoardGraphics && !BoardDisks.Contains(c))];
        RenderSticks(_specs.Memory);
        HasSpecs = true;
        SelectPart(cards.Find(c => c.Part.Id == _selectedId) ?? cards.FirstOrDefault());
        if (IsSheetOpen)
        {
            RenderSheet();
        }
    }

    private static bool Same(IReadOnlyList<SpecPart> a, IReadOnlyList<SpecPart> b) =>
        a.Count == b.Count && a.Zip(b).All(pair => pair.First with { Rows = pair.Second.Rows } == pair.Second && pair.First.Rows.SequenceEqual(pair.Second.Rows));

    /// <summary>Com vídeo integrado e dedicado, na placa aparece a que tem mais memória.</summary>
    private static SpecCard? MainGraphics(List<SpecCard> cards, PcSpecs specs)
    {
        var graphics = cards.FindAll(c => c.Part.Kind == SpecKind.Graphics);
        return graphics.Count == 0 ? null : graphics.Zip(specs.Graphics).MaxBy(pair => pair.Second.MemoryBytes ?? 0).First;
    }

    private void RenderSticks(MemorySpec? memory)
    {
        if (memory is null)
        {
            (Sticks, MemoryTotal, MemorySlots) = ([], string.Empty, string.Empty);
            return;
        }

        var free = SpecBuilder.FreeSlots(memory);
        var count = Math.Min(MostSticks, memory.Modules.Count + (free ?? 0));
        var width = count > 4 ? 16 : 38;
        Sticks =
        [
            .. memory.Modules.Select(m => new MemoryStick(SpecText.Memory(m.Bytes), true, width))
                .Concat(Enumerable.Repeat(new MemoryStick("livre", false, width), free ?? 0)).Take(count),
        ];
        MemoryTotal = SpecText.Memory(memory.Modules.Count > 0 ? memory.InstalledBytes : memory.UsableBytes ?? 0);
        MemorySlots = free switch
        {
            null => string.Empty,
            0 => "nenhum encaixe livre",
            { } n => $"{n} de {memory.Slots} {(n == 1 ? "livre" : "livres")}",
        };
    }

    // ---------- Ficha técnica ----------

    [ObservableProperty]
    public partial bool IsSheetOpen { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveSheetCommand), nameof(CopySheetCommand))]
    public partial SpecSheet? Sheet { get; set; }

    [ObservableProperty]
    public partial bool SheetHealth { get; set; } = true;

    [ObservableProperty]
    public partial bool SheetSerials { get; set; }

    [ObservableProperty]
    public partial bool SheetIdentity { get; set; }

    [ObservableProperty]
    public partial bool SheetNetwork { get; set; }

    partial void OnSheetHealthChanged(bool value) => RenderSheet();

    partial void OnSheetSerialsChanged(bool value) => RenderSheet();

    partial void OnSheetIdentityChanged(bool value) => RenderSheet();

    partial void OnSheetNetworkChanged(bool value) => RenderSheet();

    private bool HasSheet => Sheet is not null;

    [RelayCommand]
    private async Task OpenSheetAsync()
    {
        // O que identifica a pessoa volta desmarcado a cada vez: ninguém envia sem querer.
        (SheetHealth, SheetSerials, SheetIdentity, SheetNetwork) = (true, false, false, false);
        IsSheetOpen = true;
        if (!_snapshot.HasData)
        {
            await _monitor.RefreshAsync();
            Render(_monitor.Current);
        }

        await LoadSpecsAsync();
        RenderSheet();
    }

    [RelayCommand]
    private void CloseSheet() => IsSheetOpen = false;

    [RelayCommand(CanExecute = nameof(HasSheet))]
    private void SaveSheet()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Salvar a ficha técnica",
            FileName = Sheet!.FileName,
            Filter = "Documento PDF|*.pdf",
            DefaultExt = ".pdf",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            File.WriteAllBytes(dialog.FileName, SpecSheetPdf.Write(Sheet));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            CloseSheet();
            Say("Não consegui salvar a ficha nesse lugar. Se ela já estiver aberta, feche e tente de novo.", error: true);
            return;
        }

        CloseSheet();
        Say($"Ficha técnica salva em {Path.GetFileName(Path.GetDirectoryName(dialog.FileName))}.");
        ShellLauncher.Open(dialog.FileName);
    }

    [RelayCommand(CanExecute = nameof(HasSheet))]
    private void CopySheet()
    {
        try
        {
            Clipboard.SetText(Sheet!.ToText());
            Say("Ficha técnica copiada. É só colar.");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Say("Outro programa está usando a área de transferência. Tente de novo.", error: true);
        }

        CloseSheet();
    }

    private void RenderSheet() => Sheet = _parts.Count == 0 ? null : SpecSheet.Create(
        _parts,
        new SheetOptions { Health = SheetHealth, Serials = SheetSerials, Identity = SheetIdentity, Network = SheetNetwork },
        _time.GetLocalNow());
}
