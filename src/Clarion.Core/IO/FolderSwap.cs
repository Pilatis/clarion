#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Clarion.Core.IO;

/// <summary>
/// Troca os arquivos de uma pasta pelos de outra, já pronta ao lado. Se algo impedir no meio, tudo
/// volta ao que era: uma atualização que falha deixa a versão antiga funcionando.
/// Também é compilado no instalador, em .NET Framework.
/// </summary>
public static class FolderSwap
{
    private const int Attempts = 5;
    private const int PauseMilliseconds = 200;

    /// <summary>Onde preparar os arquivos novos: no mesmo disco, para a troca ser só mudar nomes.</summary>
    public static string StagingFor(string folder) => Beside(folder, ".novo");

    /// <param name="staging">Pasta com os arquivos novos. Some no fim.</param>
    /// <param name="folder">Pasta que recebe os arquivos.</param>
    /// <param name="removeOld">Tirar também o que a pasta tem e a nova não. Falso se a pasta tem coisas que não são nossas.</param>
    public static void Replace(string staging, string folder, bool removeOld)
    {
        var backup = Beside(folder, ".antigo");
        Remove(backup);
        Directory.CreateDirectory(folder);

        var incoming = FilesIn(staging);
        var existing = removeOld ? FilesIn(folder, staging, backup) : incoming.Where(f => File.Exists(Path.Combine(folder, f))).ToList();
        var wanted = new HashSet<string>(incoming, StringComparer.OrdinalIgnoreCase);
        var saved = new List<string>();
        var placed = new List<string>();
        try
        {
            foreach (var file in existing)
            {
                try
                {
                    Move(Path.Combine(folder, file), Path.Combine(backup, file));
                    saved.Add(file);
                }
                catch (Exception error) when (!wanted.Contains(file) && error is IOException or UnauthorizedAccessException)
                {
                    // Sobra da versão antiga em uso: ficar para trás não atrapalha a nova.
                }
            }

            foreach (var file in incoming)
            {
                Move(Path.Combine(staging, file), Path.Combine(folder, file));
                placed.Add(file);
            }
        }
        catch
        {
            foreach (var file in placed)
            {
                Attempt(() => File.Delete(Path.Combine(folder, file)));
            }

            foreach (var file in saved)
            {
                Attempt(() => Move(Path.Combine(backup, file), Path.Combine(folder, file)));
            }

            // Se algum arquivo antigo não pôde voltar, a cópia dele continua ao lado.
            if (Directory.Exists(backup) && FilesIn(backup).Count == 0)
            {
                Remove(backup);
            }

            Remove(staging);
            throw;
        }

        Remove(backup);
        Remove(staging);
        if (removeOld)
        {
            RemoveEmptyFolders(folder);
        }
    }

    /// <summary>Apaga a pasta inteira, se der.</summary>
    public static void Remove(string folder)
    {
        if (Directory.Exists(folder))
        {
            Attempt(() => Directory.Delete(folder, recursive: true));
        }
    }

    private static string Beside(string folder, string ending) => folder.TrimEnd('\\', '/') + ending;

    private static List<string> FilesIn(string folder, params string[] except)
    {
        var start = folder.TrimEnd('\\', '/').Length + 1;
        return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => !except.Any(e => f.StartsWith(e + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            .Select(f => f.Substring(start))
            .ToList();
    }

    /// <summary>O antivírus segura um arquivo recém-gravado por um instante: tenta de novo antes de desistir.</summary>
    private static void Move(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(from, to);
                return;
            }
            catch (Exception error) when (attempt < Attempts && error is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(PauseMilliseconds);
            }
        }
    }

    private static void RemoveEmptyFolders(string folder)
    {
        foreach (var child in Directory.EnumerateDirectories(folder).ToList())
        {
            RemoveEmptyFolders(child);
            if (!Directory.EnumerateFileSystemEntries(child).Any())
            {
                Attempt(() => Directory.Delete(child));
            }
        }
    }

    private static void Attempt(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Arquivo em uso: fica para a próxima instalação tirar.
        }
    }
}
