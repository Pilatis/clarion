using CommunityToolkit.Mvvm.ComponentModel;

namespace Limpador.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    public MainViewModel(HomeViewModel home, CleanupViewModel cleanup, MemoryViewModel memory, SettingsViewModel settings)
    {
        Home = home;
        Cleanup = cleanup;
        Memory = memory;
        Items =
        [
            new NavItem("inicio", "Início", "", home),
            new NavItem("limpeza", "Limpeza", "", cleanup),
            new NavItem("memoria", "Memória", "", memory),
            new NavItem("configuracoes", "Configurações", "", settings),
        ];
        PrimaryItems = [.. Items.Take(3)];
        FooterItems = [Items[3]];
        SelectedItem = Items[0];
        home.NavigateRequested += (_, key) => Navigate(key);
    }

    public HomeViewModel Home { get; }

    public CleanupViewModel Cleanup { get; }

    public MemoryViewModel Memory { get; }

    public IReadOnlyList<NavItem> Items { get; }

    /// <summary>Telas no topo do trilho lateral.</summary>
    public IReadOnlyList<NavItem> PrimaryItems { get; }

    /// <summary>Telas no pé do trilho lateral (configurações).</summary>
    public IReadOnlyList<NavItem> FooterItems { get; }

    [ObservableProperty]
    public partial NavItem SelectedItem { get; set; }

    public void Navigate(string key)
    {
        var item = Items.FirstOrDefault(i => i.Key == key);
        if (item is not null)
        {
            SelectedItem = item;
        }
    }
}
