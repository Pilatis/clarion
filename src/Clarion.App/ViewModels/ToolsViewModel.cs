using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Clarion.App.ViewModels;

/// <summary>Uma ferramenta do grupo "Ferramentas", com a frase que explica para que serve.</summary>
public sealed record ToolItem(NavItem Nav, string Description, int Index)
{
    public string Key => Nav.Key;

    public string Title => Nav.Title;

    public string Glyph => Nav.Glyph;
}

/// <summary>
/// Página "Ferramentas": reúne o que não precisa ficar no menu lateral o tempo todo
/// (saúde do PC, arquivos pesados, duplicados, programas, processos, inicialização e drivers).
/// </summary>
public sealed partial class ToolsViewModel(Action<string> navigate) : ObservableObject
{
    public IReadOnlyList<ToolItem> Tools { get; private set; } = [];

    public void SetTools(IEnumerable<NavItem> tools, IReadOnlyDictionary<string, string> descriptions) =>
        Tools = [.. tools.Select((t, i) => new ToolItem(t, descriptions.GetValueOrDefault(t.Key, string.Empty), i))];

    [RelayCommand]
    private void Open(ToolItem? tool)
    {
        if (tool is not null)
        {
            navigate(tool.Key);
        }
    }
}
