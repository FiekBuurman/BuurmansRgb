using System.Windows;

namespace BuurmansRgb.UI.Views;

// The size of a dialog with SizeToContent and the title bar of our own (ConfirmDialog, WledAddDialog).
internal static class DialogSize
{
    // SizeToContent measures the window with the frame of Windows, which the WindowChrome takes
    // away; WPF does not measure again on its own, which left empty space on the right and at
    // the bottom. Measured again, the window is its content plus its border. WPF already centered
    // it on its owner with the size of before, so it shrinks around its center and stays in the
    // middle of the owner; a window that is put somewhere itself stays there. From
    // OnSourceInitialized.
    public static void FitContent(Window window)
    {
        var before = window.RenderSize;
        window.InvalidateMeasure();
        window.UpdateLayout();
        if (window.WindowStartupLocation == WindowStartupLocation.Manual || before.Width == 0 || before.Height == 0)
        {
            return;
        }

        window.Left -= (window.RenderSize.Width - before.Width) / 2;
        window.Top -= (window.RenderSize.Height - before.Height) / 2;
    }
}
