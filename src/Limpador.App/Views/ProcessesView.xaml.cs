using System.Windows.Controls;
using Limpador.App.ViewModels;

namespace Limpador.App.Views;

public partial class ProcessesView : UserControl
{
    private bool _running;

    public ProcessesView()
    {
        InitializeComponent();
        // As leituras de processos só rodam enquanto a tela está aberta.
        Loaded += (_, _) =>
        {
            if (!_running && DataContext is ProcessesViewModel vm)
            {
                _running = true;
                vm.Start();
            }
        };
        Unloaded += (_, _) =>
        {
            if (_running && DataContext is ProcessesViewModel vm)
            {
                _running = false;
                vm.Stop();
            }
        };
    }
}
