using System.Windows.Controls;
using Clarion.App.Controls;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
        WhileVisible.Run<HomeViewModel>(
            this,
            vm =>
            {
                vm.OnShown();
                vm.StartLive();
            },
            vm => vm.StopLive());
    }
}
