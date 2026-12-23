namespace BuurmansRgb.Core;

// A small image of one monitor, row by row from the top left. It is filled again for every new
// image, so nothing is allocated per frame. Not safe to use from two threads at once.
public sealed class ScreenFrame
{
    public const int MaximumLongSide = 80;
    public const int MaximumPixels = MaximumLongSide * MaximumLongSide;

    private readonly RgbColor[] _pixels = new RgbColor[MaximumPixels];

    public int Width { get; private set; }

    public int Height { get; private set; }

    // From Stopwatch.GetTimestamp, which is the same clock in every process.
    public long Timestamp { get; private set; }

    public ReadOnlySpan<RgbColor> Pixels => _pixels.AsSpan(0, Width * Height);

    public Span<RgbColor> Resize(int width, int height, long timestamp)
    {
        ThrowIfInvalidSide(width, nameof(width));
        ThrowIfInvalidSide(height, nameof(height));
        Width = width;
        Height = height;
        Timestamp = timestamp;
        return _pixels.AsSpan(0, width * height);
    }

    public void CopyTo(ScreenFrame target) =>
        Pixels.CopyTo(target.Resize(Width, Height, Timestamp));

    public void Clear()
    {
        Width = 0;
        Height = 0;
        Timestamp = 0;
        Array.Clear(_pixels);
    }

    public static bool IsValidSide(int side) => side is > 0 and <= MaximumLongSide;

    private static void ThrowIfInvalidSide(int side, string name)
    {
        if (!IsValidSide(side))
        {
            throw new ArgumentOutOfRangeException(name, side, $"A side of a screen frame is 1 to {MaximumLongSide} pixels.");
        }
    }
}
