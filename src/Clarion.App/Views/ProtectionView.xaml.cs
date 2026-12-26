using System.Windows.Controls;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

public partial class ProtectionView : UserControl
{
    public ProtectionView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (DataContext is ProtectionViewModel protection)
            {
                await protection.RefreshAsync();
            }
        };
    }
}
