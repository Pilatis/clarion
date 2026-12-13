using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Limpador.Core.Formatting;

namespace Limpador.App.ViewModels;

/// <summary>Tela inicial: um resumo de como o PC está agora.</summary>
public sealed partial class HomeViewModel : ObservableObject
{
    public HomeViewModel(CleanupViewModel cleanup, MemoryViewModel memory)
    {
        Cleanup = cleanup;
        Memory = memory;
        Cleanup.PropertyChanged += OnChildChanged;
        Memory.PropertyChanged += OnChildChanged;
        DriveText = ReadSystemDrive();
    }

    public event EventHandler<string>? NavigateRequested;

    public CleanupViewModel Cleanup { get; }

    public MemoryViewModel Memory { get; }

    public string Greeting => DateTime.Now.Hour switch
    {
        < 5 => "Boa noite",
        < 12 => "Bom dia",
        < 18 => "Boa tarde",
        _ => "Boa noite",
    };

    /// <summary>A frase principal da tela, que resume o estado do PC.</summary>
    public string Headline
    {
        get
        {
            if (Memory.Level == MemoryLevel.High)
            {
                return "A memória está quase cheia";
            }

            if (Cleanup.IsNotAnalyzed)
            {
                return "Vamos ver como está seu PC";
            }

            return Cleanup.FoundBytes > 500L * 1024 * 1024
                ? $"Dá para liberar {ByteSize.Format(Cleanup.FoundBytes)}"
                : "Seu PC está em ordem";
        }
    }

    [ObservableProperty]
    public partial string DriveText { get; set; }

    [RelayCommand]
    private async Task AnalyzeAsync()
    {
        if (Cleanup.AnalyzeCommand.CanExecute(null))
        {
            await Cleanup.AnalyzeCommand.ExecuteAsync(null);
        }

        DriveText = ReadSystemDrive();
    }

    [RelayCommand]
    private void Navigate(string key) => NavigateRequested?.Invoke(this, key);

    private void OnChildChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MemoryViewModel.Level) or nameof(CleanupViewModel.FoundBytes) or nameof(CleanupViewModel.State))
        {
            OnPropertyChanged(nameof(Headline));
        }
    }

    private static string ReadSystemDrive()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var drive = new DriveInfo(root);
            return $"{ByteSize.Format(drive.AvailableFreeSpace)} livres de {ByteSize.Format(drive.TotalSize)} no disco {root.TrimEnd('\\')}";
        }
        catch (IOException)
        {
            return string.Empty;
        }
    }
}
