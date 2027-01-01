using BuurmansRgb.Core;

namespace BuurmansRgb.Effects;

// A monitor turns a channel value into light with a curve and an LED does not, so a mixed color looks
// pale on an LED: the lower channels give too much light. This lowers them against the highest one,
// which stays as it is, so the LED does not get darker. Gray, white and a pure color do not change.
public sealed class ColorStrength
{
    // At the default strength of 60 % this is a curve of 2.2, that of a monitor.
    private const float CurveRange = 2f;

    private const float PercentPerUnit = 100f;

    private readonly float _curve;

    public ColorStrength(int percent) => _curve = 1f + CurveRange * percent / PercentPerUnit;

    public RgbColor Apply(RgbColor color)
    {
        var highest = Math.Max(color.R, Math.Max(color.G, color.B));
        return highest == 0 ? color : new(Lower(color.R, highest), Lower(color.G, highest), Lower(color.B, highest));
    }

    private byte Lower(byte channel, byte highest) =>
        channel == highest ? channel : (byte)MathF.Round(highest * MathF.Pow(channel / (float)highest, _curve));
}
