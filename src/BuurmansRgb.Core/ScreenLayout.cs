namespace BuurmansRgb.Core;

public sealed record ScreenLayout
{
    public const int DefaultDepth = 10;
    public const int MinDepth = 1;
    public const int MaxDepth = 50;
    public const int DefaultSmoothing = 150;
    public const int MaxSmoothing = 2000;

    public static ScreenLayout Default { get; } = new();

    public string MonitorId { get; init; } = ScreenMonitor.MainId;

    // The name when it was chosen, to tell which monitor is missing.
    public string? MonitorName { get; init; }

    // Null spreads the LEDs of the device around the whole monitor.
    public ScreenLedCounts? Leds { get; init; }

    public ScreenCorner StartCorner { get; init; } = ScreenCorner.BottomLeft;

    public bool IsClockwise { get; init; } = true;

    // The number of LEDs that would fit in the gap in the middle of the bottom.
    public int BottomGap { get; init; }

    // Percent of the image, measured from the edge.
    public int Depth { get; init; } = DefaultDepth;

    // The time constant in milliseconds.
    public int Smoothing { get; init; } = DefaultSmoothing;
}
