using BuurmansRgb.Capture.Monitors;
using BuurmansRgb.Core;

namespace BuurmansRgb.Capture.Frames;

// The small image in the memory of the graphics card's driver: blue, green, red and one unused byte per pixel.
internal readonly ref struct ScreenImage(ReadOnlySpan<byte> bytes, int stride, int width, int height)
{
    private const int BytesPerPixel = 4;

    private readonly ReadOnlySpan<byte> _bytes = bytes;

    // Desktop Duplication always gives the image as the panel scans it, so a rotated monitor has to be turned here.
    public void CopyTo(ScreenFrame frame, ScreenRotation rotation, long timestamp)
    {
        var isTurned = rotation is ScreenRotation.Clockwise90 or ScreenRotation.Clockwise270;
        var frameWidth = isTurned ? height : width;
        var frameHeight = isTurned ? width : height;
        var target = frame.Resize(frameWidth, frameHeight, timestamp);
        for (var sourceY = 0; sourceY < height; sourceY++)
        {
            var row = _bytes.Slice(sourceY * stride, width * BytesPerPixel);
            for (var sourceX = 0; sourceX < width; sourceX++)
            {
                var (x, y) = rotation switch
                {
                    ScreenRotation.Clockwise90 => (height - 1 - sourceY, sourceX),
                    ScreenRotation.Clockwise180 => (width - 1 - sourceX, height - 1 - sourceY),
                    ScreenRotation.Clockwise270 => (sourceY, width - 1 - sourceX),
                    _ => (sourceX, sourceY),
                };
                var pixel = row.Slice(sourceX * BytesPerPixel, BytesPerPixel);
                target[(y * frameWidth) + x] = new RgbColor(pixel[2], pixel[1], pixel[0]);
            }
        }
    }
}
