using CommunityToolkit.Mvvm.ComponentModel;
using Clarion.Core.DiskUsage;
using Clarion.Core.Formatting;

namespace Clarion.App.ViewModels;

/// <summary>Um lugar que dá para analisar: uma unidade ou a pasta do usuário.</summary>
/// <param name="ExpectedBytes">Espaço ocupado da unidade, para estimar o progresso; nulo quando não se sabe.</param>
public sealed record ScanLocation(string Label, string Path, string Detail, string Glyph, long? ExpectedBytes = null);

/// <summary>Um bloco do mapa: uma pasta, os arquivos soltos ou o resto.</summary>
public sealed record TreemapBlock(string Label, long Size, int ColorIndex, FolderUsage? Folder)
{
    public string SizeText => ByteSize.Format(Size);

    public bool CanOpen => Folder is not null;
}

/// <summary>Uma pasta no caminho de navegação ("C: › Users › ana").</summary>
public sealed record Breadcrumb(string Label, FolderUsage Folder);

/// <summary>Um filtro por tipo de arquivo, com o total ocupado.</summary>
public sealed partial class KindChoice(FileKind? kind, string name, long size, int index) : ObservableObject
{
    public FileKind? Kind { get; } = kind;

    public string Name { get; } = name;

    public string SizeText => Kind is null ? string.Empty : ByteSize.Format(size);

    public int Index { get; } = index;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>Uma linha da lista de arquivos grandes.</summary>
public sealed partial class LargeFileItem(LargeFile file, string? blockedReason, double fraction) : ObservableObject
{
    private static readonly System.Globalization.CultureInfo s_culture = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

    public LargeFile File { get; } = file;

    public string Name => File.Name;

    public string Folder => File.Folder;

    public string SizeText => ByteSize.Format(File.Size);

    public string DateText => File.LastWriteTimeUtc.ToLocalTime().ToString("d 'de' MMM 'de' yyyy", s_culture);

    public string KindName => FileKinds.DisplayName(File.Kind);

    /// <summary>Imagens, vídeos, áudio e documentos podem ser abertos direto pelo menu.</summary>
    public bool CanOpen => Services.FileActions.CanOpen(File.Kind);

    public string OpenText => Services.FileActions.OpenText(File.Kind);

    public string Glyph => GlyphFor(File.Kind);

    /// <summary>Ícone de cada tipo de arquivo.</summary>
    public static string GlyphFor(FileKind kind) => kind switch
    {
        FileKind.Video => "",
        FileKind.Imagem => "",
        FileKind.Audio => "",
        FileKind.Instalador => "",
        FileKind.Compactado => "",
        FileKind.ImagemDeDisco => "",
        FileKind.Documento => "",
        FileKind.Sistema => "",
        _ => "",
    };

    public double Fraction { get; } = fraction;

    public string? BlockedReason { get; } = blockedReason;

    public bool CanRemove => BlockedReason is null;

    public string Tooltip => CanRemove ? File.Path : $"{File.Path}\nProtegido: {BlockedReason}";

    [ObservableProperty]
    public partial bool IsChecked { get; set; }
}

/// <summary>O que aparece em "Ver origem e detalhes" de um arquivo.</summary>
public sealed record FileDetails(
    LargeFileItem Item,
    string Origin,
    string CreatedText,
    string ModifiedText,
    string? DownloadedFrom,
    string? DownloadPage,
    string? ZoneText)
{
    public bool HasDownload => DownloadedFrom is not null || DownloadPage is not null || ZoneText is not null;
}
