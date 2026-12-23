using System.ComponentModel;
using System.Runtime.InteropServices;

namespace BuurmansRgb.UI.Tests;

// A Windows desktop of the test process alone, which nobody sees. Off screen is not enough for a test
// that needs the focus: on the desktop of the user, Windows makes the window that asks for the focus
// the foreground window whenever it may, and takes the keyboard focus from it again as soon as
// another window, of another test or of the user, comes to the foreground. Here no window ever is the
// foreground window, so each keeps the focus of its own thread, and the user keeps theirs.
internal static class TestDesktop
{
    private const uint GenericAll = 0x10000000;

    // Never closed: Windows does that when the process ends.
    private static readonly Lazy<nint> s_desktop = new(Create);

    // Puts the calling thread on the desktop; only for a thread that has no window yet.
    public static void Enter()
    {
        if (!SetThreadDesktop(s_desktop.Value))
        {
            throw new Win32Exception();
        }
    }

    private static nint Create()
    {
        var desktop = CreateDesktop($"BuurmansRgb.UI.Tests.{Environment.ProcessId}", 0, 0, 0, GenericAll, 0);
        return desktop != 0 ? desktop : throw new Win32Exception();
    }

    [DllImport("user32.dll", EntryPoint = "CreateDesktopW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateDesktop(string name, nint device, nint deviceMode, uint flags, uint access, nint security);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetThreadDesktop(nint desktop);
}
