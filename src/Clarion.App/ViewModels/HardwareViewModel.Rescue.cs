using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.Formatting;
using Clarion.Core.Hardware;
using Microsoft.Win32;

namespace Clarion.App.ViewModels;

/// <summary>A cópia dos arquivos de um disco em risco para outro lugar.</summary>
public sealed partial class HardwareViewModel
{
    private DiskIdentity? _risky;
    private CancellationTokenSource? _rescueStop;

    /// <summary>Há um disco com letra que pode falhar: a cópia vira o botão principal.</summary>
    [ObservableProperty]
    public partial bool CanRescue { get; set; }

    [ObservableProperty]
    public partial string OpenDiskText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RescueCommand), nameof(StopRescueCommand))]
    public partial bool IsRescuing { get; set; }

    [ObservableProperty]
    public partial double RescuePercent { get; set; }

    [ObservableProperty]
    public partial string RescueText { get; set; } = string.Empty;

    private bool CanStartRescue => !IsRescuing;

    private void RenderRescue(HardwareSnapshot snapshot)
    {
        _risky = snapshot.WorstDisk is { Verdict.State: PartState.Critical, Disk: { Letters.Count: > 0 } disk } ? disk : null;
        CanRescue = _risky is not null;
        OpenDiskText = _risky is null ? string.Empty : $"Abrir o disco {_risky.Letters[0]}";
    }

    [RelayCommand]
    private void OpenRiskyDisk()
    {
        if (_risky is { } disk)
        {
            ShellLauncher.Open(disk.Letters[0] + @"\");
        }
    }

    [RelayCommand(CanExecute = nameof(IsRescuing))]
    private void StopRescue() => _rescueStop?.Cancel();

    [RelayCommand(CanExecute = nameof(CanStartRescue))]
    private async Task RescueAsync()
    {
        if (_risky is not { } disk)
        {
            return;
        }

        var dialog = new OpenFolderDialog { Title = "Onde guardar a cópia? Escolha outro disco ou um HD externo" };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var letter = Path.GetPathRoot(dialog.FolderName)?.TrimEnd('\\') ?? string.Empty;
        if (disk.Letters.Contains(letter, StringComparer.OrdinalIgnoreCase))
        {
            Say($"Essa pasta fica no próprio disco que pode falhar ({letter}). Escolha outro disco.", error: true);
            return;
        }

        var target = Path.Combine(dialog.FolderName, "Cópia de segurança do Clarion");
        _rescueStop?.Dispose();
        _rescueStop = new CancellationTokenSource();
        var token = _rescueStop.Token;
        (RescuePercent, RescueText, IsRescuing) = (0, "Vendo o que há para copiar", true);
        try
        {
            var last = DateTimeOffset.MinValue;
            var progress = new Progress<RescueProgress>(p =>
            {
                // Milhares de arquivos por segundo: a tela não precisa de todos.
                if (_time.GetUtcNow() - last > TimeSpan.FromMilliseconds(120))
                {
                    last = _time.GetUtcNow();
                    RenderRescueProgress(p);
                }
            });
            var result = await Task.Run(() => RescueCopy.RunAsync(RescueFolders(disk, target), progress, token));
            Say(Describe(result), error: result.OutOfSpace || result.Failed.Count > 0);
            if (result.Failed.Count > 0)
            {
                await WriteFailuresAsync(target, result.Failed);
            }

            if (result.Copied + result.AlreadyThere > 0)
            {
                ShellLauncher.Open(target);
            }
        }
        finally
        {
            IsRescuing = false;
        }
    }

    private void RenderRescueProgress(RescueProgress p)
    {
        RescuePercent = p.Percent;
        RescueText = p.Counting
            ? $"Vendo o que há para copiar: {p.TotalFiles.ToString("N0", s_culture)} arquivos até agora"
            : $"{ByteSize.Format(p.Bytes)} de {ByteSize.Format(p.TotalBytes)}, {p.Files.ToString("N0", s_culture)} de {p.TotalFiles.ToString("N0", s_culture)} arquivos";
    }

    /// <summary>
    /// Do disco do Windows, só as pastas da pessoa: programas não funcionam copiados. Dos outros, tudo.
    /// </summary>
    private static List<RescueFolder> RescueFolders(DiskIdentity disk, string target)
    {
        var system = Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\');
        var folders = new List<RescueFolder>();
        foreach (var letter in disk.Letters)
        {
            if (!letter.Equals(system, StringComparison.OrdinalIgnoreCase))
            {
                folders.Add(new RescueFolder(letter + @"\", Path.Combine(target, $"Disco {letter[0]}")));
            }
        }

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] mine =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Path.Combine(profile, "Downloads"),
        ];
        folders.AddRange(mine.Where(f => f.Length > 0 && Directory.Exists(f) && disk.Letters.Any(l => l.Equals(system, StringComparison.OrdinalIgnoreCase) && f.StartsWith(l, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(f => new RescueFolder(f, Path.Combine(target, Path.GetFileName(f)))));
        return folders;
    }

    private static string Describe(RescueResult result)
    {
        var copied = (result.Copied + result.AlreadyThere).ToString("N0", s_culture);
        return result switch
        {
            { OutOfSpace: true } => $"O disco de destino encheu. {copied} arquivos já estão lá; libere espaço ou escolha outro lugar e copie de novo para continuar.",
            { Stopped: true } => $"Cópia parada. {copied} arquivos já estão guardados, e copiar de novo para o mesmo lugar continua de onde parou.",
            { Failed.Count: > 0 } => $"{copied} arquivos guardados. {(result.Failed.Count == 1 ? "1 item não abriu" : $"{result.Failed.Count.ToString("N0", s_culture)} itens não abriram")}; a lista está na pasta da cópia.",
            { Copied: 0, AlreadyThere: 0 } => "Não achei arquivos para copiar nesse disco.",
            _ => $"Pronto, {copied} arquivos guardados.",
        };
    }

    private static async Task WriteFailuresAsync(string target, IReadOnlyList<string> failed)
    {
        try
        {
            Directory.CreateDirectory(target);
            await File.WriteAllLinesAsync(Path.Combine(target, "Não consegui copiar.txt"), failed);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A lista é uma ajuda; sem ela, o aviso já disse quantos ficaram.
        }
    }
}
