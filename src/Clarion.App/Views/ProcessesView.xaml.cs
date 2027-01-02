using System.Windows.Controls;
using Clarion.App.Controls;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

public partial class ProcessesView : UserControl
{
    public ProcessesView()
    {
        InitializeComponent();

        // As leituras de processos só rodam com a tela à vista.
        WhileVisible.Run<ProcessesViewModel>(this, vm => vm.Start(), vm => vm.Stop());
    }
}
