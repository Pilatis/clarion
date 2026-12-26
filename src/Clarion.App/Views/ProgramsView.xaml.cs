using System.Windows.Controls;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

public partial class ProgramsView : UserControl
{
    public ProgramsView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (DataContext is ProgramsViewModel { Items.Count: 0 } vm && vm.RefreshCommand.CanExecute(null))
            {
                vm.RefreshCommand.Execute(null);
            }
        };
    }
}
