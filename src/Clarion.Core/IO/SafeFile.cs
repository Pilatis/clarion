using System.Text;

namespace Clarion.Core.IO;

/// <summary>Lê e grava os arquivos do Clarion sem perder o que já estava guardado.</summary>
public static class SafeFile
{
    /// <summary>Fim do nome da cópia guardada de um arquivo que não deu para entender.</summary>
    public const string BrokenExtension = ".corrompido";

    private const int Attempts = 3;
    private static readonly TimeSpan s_pause = TimeSpan.FromMilliseconds(60);
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Troca o arquivo inteiro de uma vez. O conteúdo chega ao disco antes da troca: sem isso, uma
    /// falta de luz pode deixar o nome novo apontando para um arquivo cheio de zeros.
    /// </summary>
    public static void Write(string path, string text)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(s_utf8.GetBytes(text));
            stream.Flush(flushToDisk: true);
        }

        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>
    /// O texto do arquivo, ou nulo se ele não existe. Antivírus e backup seguram o arquivo por um
    /// instante: tenta de novo antes de desistir, porque quem desiste começa do zero.
    /// </summary>
    public static string? Read(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllText(path) : null;
            }
            catch (IOException) when (attempt < Attempts)
            {
                Thread.Sleep(s_pause);
            }
        }
    }

    /// <summary>Guarda uma cópia do arquivo estragado, porque a próxima gravação vai passar por cima dele.</summary>
    public static void KeepBroken(string path)
    {
        try
        {
            File.Copy(path, path + BrokenExtension, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Sem a cópia, o app começa do zero do mesmo jeito.
        }
    }
}
