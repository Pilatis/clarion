using System.Windows.Controls;
using Clarion.App.Controls;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

public partial class AnalyticsView : UserControl
{
    public AnalyticsView()
    {
        InitializeComponent();

        // As leituras de processos só rodam com a tela à vista.
        WhileVisible.Run<AnalyticsViewModel>(this, vm => vm.Start(), vm => vm.Stop());
    }
}
