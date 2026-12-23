using BuurmansRgb.Core;

namespace BuurmansRgb.Engine.Lighting;

internal sealed class FirstLedFlash(TimeSpan start, int ledCount) : IDeviceFlash
{
    private const double LedsPerSecond = 30.0;

    public static TimeSpan FirstLedDuration { get; } = TimeSpan.FromSeconds(3);

    public static TimeSpan MinWalkDuration { get; } = TimeSpan.FromSeconds(4);

    public static TimeSpan MaxWalkDuration { get; } = TimeSpan.FromSeconds(12);

    private readonly TimeSpan _walkDuration = WalkDuration(ledCount);

    public static TimeSpan WalkDuration(int ledCount) =>
        TimeSpan.FromSeconds(Math.Clamp(ledCount / LedsPerSecond, MinWalkDuration.TotalSeconds, MaxWalkDuration.TotalSeconds));

    public bool IsOver(TimeSpan time) => time - start >= FirstLedDuration + _walkDuration;

    public void Render(Span<RgbColor> leds, TimeSpan time)
    {
        var walked = Math.Max((time - start - FirstLedDuration) / _walkDuration, 0.0);
        leds.Clear();
        leds[Math.Min((int)(walked * ledCount), ledCount - 1)] = RgbColor.White;
    }
}
