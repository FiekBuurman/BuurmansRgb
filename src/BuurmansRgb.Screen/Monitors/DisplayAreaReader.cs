using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace BuurmansRgb.Screen.Monitors;

public static unsafe class DisplayAreaReader
{
    // Null when the monitor is not there any more.
    public static DisplayArea? Find(string gdiDeviceName)
    {
        using var physicalPixels = new PhysicalPixelScope();
        var mode = new DEVMODEW { dmSize = (ushort)sizeof(DEVMODEW) };
        if (!PInvoke.EnumDisplaySettings(gdiDeviceName, ENUM_DISPLAY_SETTINGS_MODE.ENUM_CURRENT_SETTINGS, ref mode))
        {
            return null;
        }

        var position = mode.Anonymous1.Anonymous2.dmPosition;
        return new DisplayArea(position.x, position.y, (int)mode.dmPelsWidth, (int)mode.dmPelsHeight);
    }
}
