using BuurmansRgb.Core;

namespace BuurmansRgb.Capture.Frames;

internal readonly record struct SmallFrameSize(int MipLevel, int Width, int Height)
{
    public static SmallFrameSize FromDesktop(int desktopWidth, int desktopHeight)
    {
        var mipLevel = 0;
        while (Math.Max(desktopWidth >> mipLevel, desktopHeight >> mipLevel) > ScreenFrame.MaximumLongSide)
        {
            mipLevel++;
        }

        var width = Math.Max(1, desktopWidth >> mipLevel);
        var height = Math.Max(1, desktopHeight >> mipLevel);
        return new SmallFrameSize(mipLevel, width, height);
    }
}
