using Windows.Win32.Graphics.Dxgi.Common;

namespace BuurmansRgb.Capture.Monitors;

internal static class ScreenRotationExtensions
{
    public static ScreenRotation FromDxgi(DXGI_MODE_ROTATION rotation)
    {
        return rotation switch
        {
            DXGI_MODE_ROTATION.DXGI_MODE_ROTATION_ROTATE90 => ScreenRotation.Clockwise90,
            DXGI_MODE_ROTATION.DXGI_MODE_ROTATION_ROTATE180 => ScreenRotation.Clockwise180,
            DXGI_MODE_ROTATION.DXGI_MODE_ROTATION_ROTATE270 => ScreenRotation.Clockwise270,
            _ => ScreenRotation.None,
        };
    }
}
