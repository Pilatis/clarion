using System.Windows.Controls;

namespace Clarion.App.Views;

public partial class SlownessView : UserControl
{
    private const double NarrowWidth = 900;

    public SlownessView()
    {
        InitializeComponent();

        // Em janela estreita, os cinco resultados passam para duas linhas.
        SizeChanged += (_, e) => Tag = e.NewSize.Width < NarrowWidth ? 3 : 5;
    }
}
