using System.Windows;
using System.Windows.Input;
using BuurmansRgb.UI.ViewModels;

namespace BuurmansRgb.UI.Views;

// "WLED toevoegen" on Apparaten: an address and Toevoegen, or Zoeken and what it found
// (WledAddViewModel), in the look of ConfirmDialog. Modal on the window; Escape, Sluiten, the
// cross and Alt+F4 close it.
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

    protected override void OnClosed(EventArgs e)
    {
        ((WledAddViewModel)DataContext).CancelSearch();
        base.OnClosed(e);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    // The row is disabled while its WLED is added and then goes, which would drop the keyboard focus.
    private void OnAddFoundClick(object sender, RoutedEventArgs e) => SearchButton.Focus();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }
}
