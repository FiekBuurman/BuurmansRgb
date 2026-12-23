using BuurmansRgb.Core;

namespace BuurmansRgb.Engine.Lighting;

internal interface IDeviceFlash
{
    bool IsOver(TimeSpan time);

    void Render(Span<RgbColor> leds, TimeSpan time);
}
