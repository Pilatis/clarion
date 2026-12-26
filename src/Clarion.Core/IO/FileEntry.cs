namespace Clarion.Core.IO;

/// <summary>Um arquivo encontrado durante a análise.</summary>
/// <param name="FullPath">Caminho completo.</param>
/// <param name="Length">Tamanho em bytes.</param>
/// <param name="LastWriteTimeUtc">Última alteração.</param>
/// <param name="Attributes">Atributos do arquivo (oculto, sistema, só na nuvem...).</param>
public sealed record FileEntry(string FullPath, long Length, DateTime LastWriteTimeUtc, FileAttributes Attributes = FileAttributes.Normal);
