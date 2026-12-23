namespace BuurmansRgb.Core;

public sealed record ScreenLedCounts(int Top, int Right, int Bottom, int Left)
{
    public const int MaximumPerSide = 1000;

    private const double VerticalShare = 9.0 / (2 * (16 + 9));

    public bool IsValid => IsValidSide(Top) && IsValidSide(Right) && IsValidSide(Bottom) && IsValidSide(Left);

    // Around a 16:9 monitor, evenly spaced.
    public static ScreenLedCounts Spread(int ledCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ledCount);
        var vertical = (int)Math.Round(ledCount * VerticalShare);
        var horizontal = ledCount - 2 * vertical;
        var top = horizontal / 2;
        return new(top, vertical, horizontal - top, vertical);
    }

    private static bool IsValidSide(int leds) => leds is >= 0 and <= MaximumPerSide;
}
