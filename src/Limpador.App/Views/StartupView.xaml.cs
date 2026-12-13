using System.Windows.Controls;
using Limpador.App.ViewModels;

namespace Limpador.App.Views;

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
