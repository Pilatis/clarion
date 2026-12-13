using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Limpador.App.ViewModels;

/// <summary>Um programa na lista de "ignorar na limpeza de memória".</summary>
public sealed partial class ProgramChoice : ObservableObject
{
    private readonly Action<string, bool> _onChanged;
    private bool _silent;

    public ProgramChoice(string name, string displayName, ImageSource? icon, string memoryText, bool isExcluded, Action<string, bool> onChanged)
    {
        Name = name;
        DisplayName = displayName;
        Icon = icon;
        MemoryText = memoryText;
        _onChanged = onChanged;
        SetExcludedSilently(isExcluded);
    }

    /// <summary>Nome do processo, sem ".exe".</summary>
    public string Name { get; }

    public string DisplayName { get; }

    public ImageSource? Icon { get; }

    public string MemoryText { get; }

    public string Initial => DisplayName.Length > 0 ? DisplayName[..1].ToUpperInvariant() : "?";

    [ObservableProperty]
    public partial bool IsExcluded { get; set; }

    /// <summary>Atualiza a marcação sem avisar de volta (quando a mudança veio de fora).</summary>
    public void SetExcludedSilently(bool value)
    {
        _silent = true;
        IsExcluded = value;
        _silent = false;
    }

    partial void OnIsExcludedChanged(bool value)
    {
        if (!_silent)
        {
            _onChanged(Name, value);
        }
    }
}
