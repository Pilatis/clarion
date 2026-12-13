using System.Windows.Controls;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

public partial class MemoryView : UserControl
{
    public MemoryView()
    {
        InitializeComponent();
        // A lista de programas é lida ao abrir a tela, para mostrar o que está aberto agora.
        Loaded += (_, _) =>
        {
            if (DataContext is MemoryViewModel vm && vm.RefreshProgramsCommand.CanExecute(null))
                vm.RefreshProgramsCommand.Execute(null);
        };
    }
}
