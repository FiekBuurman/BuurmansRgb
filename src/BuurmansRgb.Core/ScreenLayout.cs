namespace BuurmansRgb.Core;

public sealed record ScreenLayout
{
    public const int DefaultDepth = 10;
    public const int MinDepth = 1;
    public const int MaxDepth = 50;
    public const int DefaultSmoothing = 150;
    public const int MaxSmoothing = 2000;
    public const int DefaultColorStrength = 60;
    public const int MaxColorStrength = 100;
    public const int MaxMonitorIdLength = 1000;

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

    // Percent; 0 sends the colors of the image as they are, which look pale on an LED.
    public int ColorStrength { get; init; } = DefaultColorStrength;

    public bool IsValid =>
        MonitorId is { Length: <= MaxMonitorIdLength }
        && MonitorName is null or { Length: <= MaxMonitorIdLength }
        && (Leds is null || Leds.IsValid)
        && Enum.IsDefined(StartCorner)
        && BottomGap is >= 0 and <= ScreenLedCounts.MaximumPerSide
        && Depth is >= MinDepth and <= MaxDepth
        && Smoothing is >= 0 and <= MaxSmoothing
        && ColorStrength is >= 0 and <= MaxColorStrength;

    // In the order of the strip; ledCount only matters while Leds is null.
    public IReadOnlyList<ScreenLedPlace> PlaceLeds(int ledCount)
    {
        var leds = Leds ?? ScreenLedCounts.Spread(ledCount);
        ScreenLedPlace[][] sides =
        [
            PlaceSide(ScreenSide.Top, leds.Top, gap: 0),
            PlaceSide(ScreenSide.Right, leds.Right, gap: 0),
            PlaceSide(ScreenSide.Bottom, leds.Bottom, BottomGap),
            PlaceSide(ScreenSide.Left, leds.Left, gap: 0),
        ];
        var firstSide = (int)StartCorner;
        var places = new List<ScreenLedPlace>();
        for (var index = 0; index < sides.Length; index++)
        {
            places.AddRange(sides[(firstSide + index) % sides.Length]);
        }

        if (!IsClockwise)
        {
            places.Reverse();
        }

        return places;
    }

    private static ScreenLedPlace[] PlaceSide(ScreenSide side, int count, int gap)
    {
        var length = (double)count + gap;
        var beforeGap = count / 2;
        var places = new ScreenLedPlace[count];
        for (var led = 0; led < count; led++)
        {
            var start = led < beforeGap ? led : led + gap;
            places[led] = new(side, start / length, (start + 1) / length);
        }

        return places;
    }
}
