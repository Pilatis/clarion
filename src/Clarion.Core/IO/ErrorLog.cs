namespace Clarion.Core.IO;

/// <summary>O registro de erros. Guarda no máximo dois arquivos do tamanho do limite, para nunca encher o disco.</summary>
public sealed class ErrorLog(string path, TimeProvider time, long limit = ErrorLog.DefaultLimit)
{
    public const long DefaultLimit = 512 * 1024;

    private readonly Lock _gate = new();

    public string FilePath { get; } = path;

    /// <summary>O arquivo anterior, guardado quando o atual encheu.</summary>
    public string PreviousPath => Path.ChangeExtension(FilePath, ".anterior" + Path.GetExtension(FilePath));

    /// <summary>Pode ser chamado de qualquer lugar; nunca lança.</summary>
    public void Add(Exception error)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                if (new FileInfo(FilePath) is { Exists: true } current && current.Length >= limit)
                {
                    File.Move(FilePath, PreviousPath, overwrite: true);
                }

                File.AppendAllText(FilePath, $"[{time.GetLocalNow():O}] {error}{Environment.NewLine}");
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                // Sem registro: o app segue do mesmo jeito.
            }
        }
    }
}
