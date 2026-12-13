using System.Windows.Controls;
using Limpador.App.ViewModels;

namespace Limpador.App.Views;

public partial class AnalyticsView : UserControl
{
    private bool _running;

    public AnalyticsView()
    {
        InitializeComponent();
        // As leituras de processos só rodam enquanto a tela está aberta.
        Loaded += (_, _) =>
        {
            if (!_running && DataContext is AnalyticsViewModel vm)
            {
                _running = true;
                vm.Start();
            }
        };
        Unloaded += (_, _) =>
        {
            if (_running && DataContext is AnalyticsViewModel vm)
            {
                _running = false;
                vm.Stop();
            }
        };
    }
}
