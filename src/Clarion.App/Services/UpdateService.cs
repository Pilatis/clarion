using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Clarion.Core.Platform;
using Clarion.Core.Updates;

namespace Clarion.App.Services;

/// <summary>
/// Procura, baixa e instala versões novas do Clarion publicadas no GitHub.
///
/// Segurança, passo a passo:
/// 1. A versão só vale se o GitHub informar a impressão digital SHA-256 do instalador.
/// 2. O download vai para uma pasta em ProgramData que só administradores e o sistema
///    conseguem alterar, para nenhum programa trocar o arquivo antes de ele rodar.
/// 3. A impressão digital é conferida no download e de novo logo antes de abrir o instalador.
/// 4. Nada é instalado sem a pessoa pedir: o app só avisa que há versão nova.
/// </summary>
public sealed class UpdateService : IDisposable
{
    private readonly HttpClient _http;

    public UpdateService()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"Clarion/{Current.ToString(3)}");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        _http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
    }

    /// <summary>Versão em uso.</summary>
    public static Version Current { get; } =
        UpdateCheck.ParseVersion(Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0])
        ?? new Version(0, 0, 0);

    /// <summary>Pasta protegida dos downloads.</summary>
    public static string DownloadFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Clarion", "Atualizacoes");

    /// <summary>Versão nova, ou null se já está na mais recente (ou se não deu para conferir).</summary>
    /// <exception cref="HttpRequestException">Sem internet ou o GitHub não respondeu.</exception>
    public async Task<UpdateInfo?> CheckAsync(CancellationToken token)
    {
        using var response = await _http.GetAsync(UpdateCheck.LatestReleaseApi, token).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null; // ainda não há versão publicada
        }

        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
        return UpdateCheck.Evaluate(json, Current);
    }

    /// <summary>Baixa o instalador e confere a impressão digital. Devolve o caminho do arquivo pronto.</summary>
    /// <exception cref="InvalidDataException">O arquivo baixado não bate com o publicado.</exception>
    public async Task<string> DownloadAsync(UpdateInfo update, IProgress<double>? progress, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (!new WindowsElevation().IsAdministrator)
        {
            throw new UnauthorizedAccessException("Para atualizar, o Clarion precisa estar aberto como administrador.");
        }

        var folder = PrepareFolder();
        var target = Path.Combine(folder, $"Clarion-Setup-{update.Version.ToString(3)}.exe");
        var partial = target + ".baixando";
        TryDelete(partial);

        using (var response = await _http.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage?.RequestUri is { } final && !UpdateCheck.IsTrustedHost(final))
            {
                throw new InvalidDataException("O download foi desviado para fora do GitHub.");
            }

            var total = response.Content.Headers.ContentLength ?? update.Size;
            await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            await using var file = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[1 << 16];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
            {
                sha.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                done += read;
                if (total > 0)
                {
                    progress?.Report(Math.Min(1, (double)done / total));
                }
            }

            if (!string.Equals(Convert.ToHexStringLower(sha.GetHashAndReset()), update.Sha256, StringComparison.Ordinal))
            {
                file.Close();
                TryDelete(partial);
                throw new InvalidDataException("O arquivo baixado não é igual ao publicado. Por segurança, ele foi apagado.");
            }
        }

        TryDelete(target);
        File.Move(partial, target);
        return target;
    }

    /// <summary>
    /// Confere o instalador de novo e abre em modo de atualização. Depois disso o Clarion fecha;
    /// o instalador termina e abre a versão nova.
    /// </summary>
    public static void LaunchInstaller(string path, string sha256)
    {
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(stream)), sha256, StringComparison.Ordinal))
            {
                throw new InvalidDataException("O instalador mudou depois do download. Por segurança, ele não foi aberto.");
            }
        }

        try
        {
            Process.Start(new ProcessStartInfo(path, "--atualizar") { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path)! })?.Dispose();
        }
        catch (Win32Exception error)
        {
            throw new InvalidOperationException("O Windows não abriu o instalador.", error);
        }
    }

    /// <summary>Apaga instaladores antigos que ficaram na pasta de downloads.</summary>
    public static void CleanOldDownloads()
    {
        try
        {
            if (!Directory.Exists(DownloadFolder))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(DownloadFolder, "Clarion-Setup-*"))
            {
                if (UpdateCheck.ParseVersion(Path.GetFileNameWithoutExtension(file).Replace("Clarion-Setup-", string.Empty, StringComparison.Ordinal)) is not { } v
                    || v <= Current)
                {
                    TryDelete(file);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Fica para a próxima.
        }
    }

    public void Dispose() => _http.Dispose();

    /// <summary>Cria a pasta e deixa só administradores e o sistema mexerem nela.</summary>
    private static string PrepareFolder()
    {
        var folder = DownloadFolder;
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        var inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        security.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));

        var info = new DirectoryInfo(folder);
        if (!info.Exists)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(folder)!);
            info.Create(security);
        }
        else
        {
            info.SetAccessControl(security);
        }

        return folder;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Em uso: fica.
        }
    }
}
