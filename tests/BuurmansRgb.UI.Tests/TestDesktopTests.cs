using System.Runtime.InteropServices;
using System.Windows.Controls;

namespace BuurmansRgb.UI.Tests;

public sealed class TestDesktopTests
{
    // On the desktop of the user the tests that need the focus fail now and then, see TestDesktop.
    [Fact]
    public void WindowOfATest_IsNotOnTheDesktopOfTheUser()
    {
        var ofTheUser = GetThreadDesktop(GetCurrentThreadId());
        nint ofTheTest = 0;

        OffscreenWindow.Run(_ => ofTheTest = GetThreadDesktop(GetCurrentThreadId()));

        Assert.NotEqual(0, ofTheTest);
        Assert.NotEqual(ofTheUser, ofTheTest);
    }

    // The focus of one test and that of another do not touch, also at the same time.
    [Fact]
    public void FocusInAnotherWindow_LeavesTheFocus() => OffscreenWindow.Run(panel =>
    {
        var button = Focused(panel);

        OffscreenWindow.Run(other => Assert.True(Focused(other).IsKeyboardFocused));
        OffscreenWindow.WaitUntilIdle();

        Assert.True(button.IsKeyboardFocused);
    });

    private static Button Focused(StackPanel panel)
    {
        var button = new Button { Content = "Button" };
        panel.Children.Add(button);
        OffscreenWindow.WaitUntilIdle();
        Assert.True(button.Focus());
        return button;
    }

    [DllImport("user32.dll")]
    private static extern nint GetThreadDesktop(uint threadId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
