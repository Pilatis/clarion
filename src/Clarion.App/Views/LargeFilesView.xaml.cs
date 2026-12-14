using System.Windows.Controls;
using System.Windows.Input;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

public partial class LargeFilesView : UserControl
{
    public LargeFilesView() => InitializeComponent();

    private void OnDetailsBackdropClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is LargeFilesViewModel vm)
        {
            vm.CloseDetailsCommand.Execute(null);
        }
    }
}
