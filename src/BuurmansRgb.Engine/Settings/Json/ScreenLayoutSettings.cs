using BuurmansRgb.Core;

namespace BuurmansRgb.Engine.Settings;

// "screen" in settings.json, see ScreenLayout. Setters for the same reason as LightingSettings.
internal sealed record ScreenLayoutSettings
{
    // Null for the main monitor.
    public string? Monitor { get; set; }

    public string? MonitorName { get; set; }

    // Without any of the four the LEDs go evenly around the monitor; with one, a missing one is 0.
    public int? Top { get; set; }

    public int? Right { get; set; }

    public int? Bottom { get; set; }

    public int? Left { get; set; }

    public ScreenCorner StartCorner { get; set; } = ScreenLayout.Default.StartCorner;

    public bool Clockwise { get; set; } = ScreenLayout.Default.IsClockwise;

    public int BottomGap { get; set; }

    public int Depth { get; set; } = ScreenLayout.DefaultDepth;

    public int Smoothing { get; set; } = ScreenLayout.DefaultSmoothing;

    public int ColorStrength { get; set; } = ScreenLayout.DefaultColorStrength;

    public static ScreenLayoutSettings? From(ScreenLayout? layout) =>
        layout is null
            ? null
            : new()
            {
                Monitor = layout.MonitorId == ScreenMonitor.MainId ? null : layout.MonitorId,
                MonitorName = layout.MonitorName,
                Top = layout.Leds?.Top,
                Right = layout.Leds?.Right,
                Bottom = layout.Leds?.Bottom,
                Left = layout.Leds?.Left,
                StartCorner = layout.StartCorner,
                Clockwise = layout.IsClockwise,
                BottomGap = layout.BottomGap,
                Depth = layout.Depth,
                Smoothing = layout.Smoothing,
                ColorStrength = layout.ColorStrength,
            };

    // Every number is kept within its range, so an edited file still loads.
    public ScreenLayout ToScreenLayout() =>
        new()
        {
            MonitorId = Monitor is { Length: <= ScreenLayout.MaxMonitorIdLength } ? Monitor : ScreenMonitor.MainId,
            MonitorName = MonitorName is { Length: <= ScreenLayout.MaxMonitorIdLength } ? MonitorName : null,
            Leds = ReadLeds(),
            StartCorner = StartCorner,
            IsClockwise = Clockwise,
            BottomGap = ClampLeds(BottomGap),
            Depth = Math.Clamp(Depth, ScreenLayout.MinDepth, ScreenLayout.MaxDepth),
            Smoothing = Math.Clamp(Smoothing, 0, ScreenLayout.MaxSmoothing),
            ColorStrength = Math.Clamp(ColorStrength, 0, ScreenLayout.MaxColorStrength),
        };

    private ScreenLedCounts? ReadLeds() =>
        (Top ?? Right ?? Bottom ?? Left) is null
            ? null
            : new(ClampLeds(Top ?? 0), ClampLeds(Right ?? 0), ClampLeds(Bottom ?? 0), ClampLeds(Left ?? 0));

    private static int ClampLeds(int leds) => Math.Clamp(leds, 0, ScreenLedCounts.MaximumPerSide);
}
