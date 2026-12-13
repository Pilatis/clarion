using System.Windows.Controls;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

public partial class StartupView : UserControl
{
    public StartupView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (DataContext is StartupViewModel vm && vm.RefreshCommand.CanExecute(null))
            {
                vm.RefreshCommand.Execute(null);
            }
        };
    }
}
