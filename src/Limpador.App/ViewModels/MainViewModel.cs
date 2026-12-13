using CommunityToolkit.Mvvm.ComponentModel;

namespace Limpador.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    public MainViewModel(
        HomeViewModel home,
        CleanupViewModel cleanup,
        MemoryViewModel memory,
        LargeFilesViewModel largeFiles,
        AnalyticsViewModel analytics,
        ProcessesViewModel processes,
        StartupViewModel startup,
        SettingsViewModel settings)
    {
        Home = home;
        Cleanup = cleanup;
        Memory = memory;
        Items =
        [
            new NavItem("inicio", "Início", "", home),
            new NavItem("limpeza", "Limpeza", "", cleanup),
            new NavItem("memoria", "Memória", "", memory),
            new NavItem("arquivos", "Arquivos pesados", "", largeFiles),
            new NavItem("analise", "Análise", "", analytics),
            new NavItem("processos", "Processos", "", processes),
            new NavItem("inicializacao", "Inicialização", "", startup),
            new NavItem("configuracoes", "Configurações", "", settings, IsFooter: true),
        ];
        SelectedItem = Items[0];
        home.NavigateRequested += (_, key) => Navigate(key);
        analytics.NavigateRequested += (_, key) => Navigate(key);
    }

    public HomeViewModel Home { get; }

    public CleanupViewModel Cleanup { get; }

    public MemoryViewModel Memory { get; }

    public IReadOnlyList<NavItem> Items { get; }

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
