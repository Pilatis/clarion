using System.Windows.Controls;
using Limpador.App.ViewModels;

namespace Limpador.App.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as HomeViewModel)?.OnShown();
    }
}
