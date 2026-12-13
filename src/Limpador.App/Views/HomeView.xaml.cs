using System.Windows.Controls;
using Limpador.App.ViewModels;

namespace Limpador.App.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (DataContext is HomeViewModel vm)
            {
                vm.OnShown();
                vm.StartLive();
            }
        };
        Unloaded += (_, _) => (DataContext as HomeViewModel)?.StopLive();
    }
}
