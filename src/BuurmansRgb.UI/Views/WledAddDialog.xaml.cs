using System.Windows;
using System.Windows.Input;
using BuurmansRgb.UI.ViewModels;

namespace BuurmansRgb.UI.Views;

// "WLED toevoegen" on Apparaten: an address and Toevoegen (WledAddViewModel), in the look of
// ConfirmDialog. Modal on the window; Escape, Sluiten, the cross and Alt+F4 close it.
public partial class WledAddDialog : Window
{
    public WledAddDialog(WledAddViewModel add)
    {
        InitializeComponent();
        DataContext = add;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        DialogSize.FitContent(this);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }
}
