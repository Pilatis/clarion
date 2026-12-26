using System.Windows.Controls;
using System.Windows.Input;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

public partial class DriversView : UserControl
{
    public DriversView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (DataContext is DriversViewModel { Loaded: false } vm && vm.RefreshCommand.CanExecute(null))
            {
                vm.RefreshCommand.Execute(null);
            }
        };
    }

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is DriversViewModel vm && List.SelectedItem is DriverItem item)
        {
            vm.ShowDetailsCommand.Execute(item);
        }
    }

    private void OnBackdropClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is DriversViewModel vm)
        {
            vm.CloseDetailsCommand.Execute(null);
        }
    }
}
