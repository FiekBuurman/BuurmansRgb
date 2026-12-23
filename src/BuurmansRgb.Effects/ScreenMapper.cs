using BuurmansRgb.Core;

namespace BuurmansRgb.Effects;

public sealed class ScreenMapper
{
    private const double PercentPerUnit = 100.0;

    private static readonly float[] LinearLight = CreateLinearLight();

    private readonly ScreenArea[] _areas;
    private readonly PixelArea[] _pixelAreas;
    private int _width;
    private int _height;

    public ScreenMapper(ScreenLayout layout, int ledCount)
    {
        var areas = CreateAreas(layout, layout.Leds ?? ScreenLedCounts.Spread(ledCount));
        _areas = [.. areas.Take(ledCount)];
        _pixelAreas = new PixelArea[_areas.Length];
    }

    // An LED past the end of the layout is black.
    public void Map(ScreenFrame frame, Span<RgbColor> leds)
    {
        leds.Clear();
        if (frame.Width == 0)
        {
            return;
        }

        UsePixelAreasOf(frame.Width, frame.Height);
        var count = Math.Min(leds.Length, _pixelAreas.Length);
        for (var led = 0; led < count; led++)
        {
            leds[led] = Average(frame, _pixelAreas[led]);
        }
    }

    private static RgbColor Average(ScreenFrame frame, PixelArea area)
    {
        var red = 0f;
        var green = 0f;
        var blue = 0f;
        for (var y = area.Top; y < area.Bottom; y++)
        {
            foreach (var pixel in frame.Pixels.Slice(y * frame.Width + area.Left, area.Right - area.Left))
            {
                red += LinearLight[pixel.R];
                green += LinearLight[pixel.G];
                blue += LinearLight[pixel.B];
            }
        }

        var count = (area.Right - area.Left) * (area.Bottom - area.Top);
        return new(ToChannel(red / count), ToChannel(green / count), ToChannel(blue / count));
    }

    private void UsePixelAreasOf(int width, int height)
    {
        if (width == _width && height == _height)
        {
            return;
        }

        _width = width;
        _height = height;
        for (var led = 0; led < _areas.Length; led++)
        {
            var area = _areas[led];
            var (left, right) = ToPixels(area.Left, area.Right, width);
            var (top, bottom) = ToPixels(area.Top, area.Bottom, height);
            _pixelAreas[led] = new(left, top, right, bottom);
        }
    }

    // Always at least one pixel, also for an LED that is smaller than that.
    private static (int From, int To) ToPixels(double from, double to, int size)
    {
        var first = Math.Clamp((int)Math.Round(from * size), 0, size - 1);
        var end = Math.Clamp((int)Math.Round(to * size), first + 1, size);
        return (first, end);
    }

    private static List<ScreenArea> CreateAreas(ScreenLayout layout, ScreenLedCounts leds)
    {
        var depth = layout.Depth / PercentPerUnit;
        List<ScreenArea>[] sides =
        [
            CreateSide(leds.Top, gap: 0, (from, to) => new(from, 0, to, depth)),
            CreateSide(leds.Right, gap: 0, (from, to) => new(1 - depth, from, 1, to)),
            CreateSide(leds.Bottom, layout.BottomGap, (from, to) => new(1 - to, 1 - depth, 1 - from, 1)),
            CreateSide(leds.Left, gap: 0, (from, to) => new(0, 1 - to, depth, 1 - from)),
        ];

        // The side that starts at a corner, going clockwise, has the number of that corner.
        var firstSide = (int)layout.StartCorner;
        var areas = new List<ScreenArea>();
        for (var index = 0; index < sides.Length; index++)
        {
            areas.AddRange(sides[(firstSide + index) % sides.Length]);
        }

        if (!layout.IsClockwise)
        {
            areas.Reverse();
        }

        return areas;
    }

    // Going clockwise along the side, from 0 at its start to 1 at its end.
    private static List<ScreenArea> CreateSide(int count, int gap, Func<double, double, ScreenArea> toArea)
    {
        var places = (double)count + gap;
        var beforeGap = count / 2;
        var areas = new List<ScreenArea>(count);
        for (var led = 0; led < count; led++)
        {
            var place = led < beforeGap ? led : led + gap;
            areas.Add(toArea(place / places, (place + 1) / places));
        }

        return areas;
    }

    private static float[] CreateLinearLight()
    {
        var values = new float[byte.MaxValue + 1];
        for (var channel = 0; channel < values.Length; channel++)
        {
            var value = channel / (double)byte.MaxValue;
            values[channel] = (float)(value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4));
        }

        return values;
    }

    // The sRGB curve, the other way around from LinearLight.
    private static byte ToChannel(float light)
    {
        var value = light <= 0.0031308f ? light * 12.92f : 1.055f * MathF.Pow(light, 1f / 2.4f) - 0.055f;
        return (byte)Math.Clamp(MathF.Round(value * byte.MaxValue), 0f, byte.MaxValue);
    }

    // From 0 at the left or top of the monitor to 1 at the right or bottom.
    private readonly record struct ScreenArea(double Left, double Top, double Right, double Bottom);

    private readonly record struct PixelArea(int Left, int Top, int Right, int Bottom);
}
