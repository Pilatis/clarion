using System.Windows.Controls;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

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
