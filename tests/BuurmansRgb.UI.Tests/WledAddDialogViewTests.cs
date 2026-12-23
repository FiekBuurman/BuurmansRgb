using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using BuurmansRgb.UI.Resources;
using BuurmansRgb.UI.ViewModels;
using BuurmansRgb.UI.Views;

namespace BuurmansRgb.UI.Tests;

// The window of "WLED toevoegen", as a real window off screen beside the window of the test, its
// owner. Shown without ShowDialog, which would take the focus of the desktop. Its session has no
// engine, so Toevoegen answers that it did not work.
[Collection(AppThemeCollection.Name)]
public sealed class WledAddDialogViewTests
{
    [Fact]
    public void Show_WhenOpened_HasTheFocusInTheAddressAndNoMessage()
    {
        Show((dialog, _) =>
        {
            var address = AddressBox(dialog);

            Assert.Same(address, FocusManager.GetFocusedElement(dialog));
            Assert.Equal(Strings.WledAddress, AutomationProperties.GetName(address));
            Assert.Equal(Strings.WledAdd, dialog.Title);
            Assert.False(AddButton(dialog).IsEnabled);
            Assert.DoesNotContain(Texts(dialog), text => text.IsVisible && text.Text == Strings.WledAddFailed);
        });
    }

    [Fact]
    public void Type_WhenAnAddressIsTyped_EnablesToevoegen()
    {
        Show((dialog, add) =>
        {
            AddressBox(dialog).Text = "192.168.1.50";
            OffscreenWindow.WaitUntilIdle();

            Assert.Equal("192.168.1.50", add.Address);
            Assert.True(AddButton(dialog).IsEnabled);
        });
    }

    [Fact]
    public void Toevoegen_WhenItFails_ShowsWhyWithAWarningMark()
    {
        Show((dialog, add) =>
        {
            add.Address = "192.168.1.50";

            add.AddCommand.Execute(null);
            OffscreenWindow.WaitUntilIdle();

            Assert.Contains(Texts(dialog), text => text.IsVisible && text.Text == Strings.WledAddFailed);
            Assert.Contains(Texts(dialog), text => text.IsVisible && AutomationProperties.GetName(text) == Strings.Warning);
            Assert.True(dialog.IsVisible);
        });
    }

    [Fact]
    public void Escape_WhenPressed_Closes()
    {
        Show((dialog, _) =>
        {
            PageViews.Press(AddressBox(dialog), Key.Escape, Keyboard.PreviewKeyDownEvent);

            Assert.False(dialog.IsVisible);
        });
    }

    private static void Show(Action<WledAddDialog, WledAddViewModel> test) => AppTheme.Run(panel =>
    {
        var add = new WledAddViewModel(new EngineSession(new UiThread(), _ => { }, _ => { }));
        var dialog = new WledAddDialog(add)
        {
            Owner = Window.GetWindow(panel)!,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = OffscreenWindow.Offset,
            Top = OffscreenWindow.Offset,
        };
        var closed = false;
        dialog.Closed += (_, _) => closed = true;
        dialog.Show();
        OffscreenWindow.WaitUntilIdle();
        try
        {
            test(dialog, add);
        }
        finally
        {
            if (!closed)
            {
                dialog.Close();
            }
        }
    });

    private static TextBox AddressBox(Window dialog) => AppTheme.Descendants<TextBox>(dialog).Single();

    private static Button AddButton(Window dialog) => AppTheme.Descendants<Button>(dialog).Single(button => Equals(button.Content, Strings.WledAddButton));

    private static IEnumerable<TextBlock> Texts(Window dialog) => AppTheme.Descendants<TextBlock>(dialog);
}
