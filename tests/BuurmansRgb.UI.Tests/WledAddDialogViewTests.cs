using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using BuurmansRgb.Contracts;
using BuurmansRgb.UI.Resources;
using BuurmansRgb.UI.Services;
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

    [Fact]
    public void Zoeken_WhenWledsAreFound_ListsThemWithAToevoegenAndTheChoiceOfAddress()
    {
        Show(WithFoundWleds(), (dialog, add) =>
        {
            Assert.DoesNotContain(AppTheme.Descendants<RadioButton>(dialog), choice => choice.IsVisible);

            Search(dialog);

            Assert.Contains(Texts(dialog), text => text.IsVisible && text.Text == "wled-bureau.local");
            Assert.Equal(Strings.WledAddButton, PageViews.ButtonNamed(dialog, "wled-bureau toevoegen").Content);
            PageViews.Named<RadioButton>(dialog, Strings.WledSaveIpAddress).IsChecked = true;
            OffscreenWindow.WaitUntilIdle();
            Assert.True(add.SavesIpAddress);
            Assert.Contains(Texts(dialog), text => text.IsVisible && text.Text == "192.168.1.50");
            Assert.DoesNotContain(Texts(dialog), text => text.Text == "wled-bureau.local");
        });
    }

    [Fact]
    public void Zoeken_WhenManyWledsAreFound_KeepsToevoegenAndSluitenInTheWindow()
    {
        var finder = new FakeWledFinder();
        finder.Wleds.AddRange(Enumerable.Range(1, 64).Select(number => new FoundWled($"wled-{number}.local", $"192.168.1.{number}", null)));
        Show(new WledAddViewModel(ConnectedSession(), finder), (dialog, _) =>
        {
            Search(dialog);

            Assert.InRange(dialog.ActualHeight, 1, 700);
        });
    }

    [Fact]
    public void ToevoegenInTheList_WhenClickedWithTheKeyboard_KeepsTheFocusInTheWindow()
    {
        Show(WithFoundWleds(), (dialog, add) =>
        {
            Search(dialog);
            var row = PageViews.ButtonNamed(dialog, "wled-bureau toevoegen");
            row.Focus();

            PageViews.Click(row);
            OffscreenWindow.WaitUntilIdle();

            Assert.Equal("wled-kast", Assert.Single(add.Found).Name);
            Assert.Same(SearchButton(dialog), FocusManager.GetFocusedElement(dialog));
        });
    }

    [Fact]
    public void Close_WhileItSearches_CancelsTheSearch()
    {
        var finder = new FakeWledFinder { Gate = new TaskCompletionSource().Task };
        Show(new WledAddViewModel(ConnectedSession(), finder), (dialog, add) =>
        {
            Search(dialog);
            Assert.True(add.IsBusy);

            dialog.Close();
            OffscreenWindow.WaitUntilIdle();

            Assert.False(add.IsBusy);
        });
    }

    private static WledAddViewModel WithFoundWleds()
    {
        var finder = new FakeWledFinder();
        finder.Wleds.AddRange([new("wled-bureau.local", "192.168.1.50", null), new("wled-kast.local", "192.168.1.51", null)]);
        return new WledAddViewModel(ConnectedSession(), finder);
    }

    private static EngineSession ConnectedSession()
    {
        var connection = new FakeEngineConnection();
        connection.FakeApi.WledProbes["wled-bureau.local"] = new(WledProbeOutcome.Found, "WLED-Bureau", 120);
        var session = new EngineSession(new UiThread(), _ => { }, _ => { });
        session.Attach(connection);
        return session;
    }

    private static void Search(Window dialog)
    {
        PageViews.Click(SearchButton(dialog));
        OffscreenWindow.WaitUntilIdle();
    }

    private static void Show(Action<WledAddDialog, WledAddViewModel> test) =>
        Show(new WledAddViewModel(new EngineSession(new UiThread(), _ => { }, _ => { })), test);

    private static void Show(WledAddViewModel add, Action<WledAddDialog, WledAddViewModel> test) => AppTheme.Run(panel =>
    {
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

    private static Button AddButton(Window dialog) => AppTheme.Descendants<Button>(dialog).Single(button => button.IsDefault);

    private static Button SearchButton(Window dialog) => AppTheme.Descendants<Button>(dialog).Single(button => Equals(button.Content, Strings.WledSearch));

    private static IEnumerable<TextBlock> Texts(Window dialog) => AppTheme.Descendants<TextBlock>(dialog);
}
