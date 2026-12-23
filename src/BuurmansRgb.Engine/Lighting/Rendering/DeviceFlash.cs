using BuurmansRgb.Core;

namespace BuurmansRgb.Engine.Lighting;

// A short blink over what a device shows, so the user can see which device in the list is which
// one in the pc: bright white and off in turn, Blinks times, then the device's own lighting again.
// It runs on the engine time, so it ends on time whatever the speed of the device's effect. It
// covers the LEDs firstLed to firstLed + ledCount, such as one zone; the other LEDs keep showing
// the effect.
internal sealed class DeviceFlash(TimeSpan start, int firstLed, int ledCount) : IDeviceFlash
{
    public const int Blinks = 3;

    // White for half a blink, off for the other half.
    public static TimeSpan BlinkDuration { get; } = TimeSpan.FromSeconds(0.5);

    public static TimeSpan Duration { get; } = BlinkDuration * Blinks;

    public bool IsOver(TimeSpan time) => time - start >= Duration;

    public void Render(Span<RgbColor> leds, TimeSpan time)
    {
        var halfBlinks = (long)((time - start) / (BlinkDuration / 2));
        leds.Slice(firstLed, ledCount).Fill(halfBlinks % 2 == 0 ? RgbColor.White : RgbColor.Black);
    }
}
