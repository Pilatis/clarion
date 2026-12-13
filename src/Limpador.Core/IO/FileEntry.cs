namespace Limpador.Core.IO;

/// <summary>Um arquivo encontrado durante a análise.</summary>
public sealed record FileEntry(string FullPath, long Length, DateTime LastWriteTimeUtc);
