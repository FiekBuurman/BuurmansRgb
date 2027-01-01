using System.Numerics;
using BuurmansRgb.Core;

namespace BuurmansRgb.Effects;

// Unlike the other effects it depends on what it showed before, so it must be kept from one render
// to the next. time has to run at the real speed.
public sealed class ScreenSyncEffect : IEffect
{
    // About 5 % of the brightest value: the dark gray of a black film scene, which an LED shows as
    // a visible glow.
    private const int NearBlack = 12;

    // Close enough to be the same color, so a color that stays the same stops changing.
    private const float SettledDistance = 0.1f;

    private readonly IScreenFrameSource _source;
    private readonly string _monitorId;
    private readonly double _smoothingMilliseconds;
    private readonly ScreenMapper _mapper;
    private readonly ColorStrength _colorStrength;
    private readonly ScreenFrame _frame = new();
    private readonly RgbColor[] _targets;
    private readonly Vector3[] _shown;
    private TimeSpan? _lastTime;

    public ScreenSyncEffect(IScreenFrameSource source, ScreenLayout layout, int ledCount)
    {
        _source = source;
        _monitorId = layout.MonitorId;
        _smoothingMilliseconds = layout.Smoothing;
        _mapper = new ScreenMapper(layout, ledCount);
        _colorStrength = new ColorStrength(layout.ColorStrength);
        _targets = new RgbColor[ledCount];
        _shown = new Vector3[ledCount];
    }

    public ScreenSyncEffect(IScreenFrameSource source, ScreenLayout layout, ScreenSyncEffect previous)
        : this(source, layout, previous._shown.Length)
    {
        previous._targets.CopyTo(_targets, 0);
        previous._shown.CopyTo(_shown, 0);
    }

    public bool IsAnimated => true;

    public void Render(Span<RgbColor> leds, TimeSpan time)
    {
        ReadTargets();
        var share = GetShare(time);
        var count = Math.Min(leds.Length, _shown.Length);
        for (var led = 0; led < count; led++)
        {
            _shown[led] = Approach(_shown[led], _targets[led], share);
            leds[led] = ToColor(_shown[led]);
        }

        leds[count..].Clear();
    }

    private void ReadTargets()
    {
        var previous = _frame.Timestamp;
        var status = _source.Read(_monitorId, _frame);
        if (status == ScreenFrameStatus.MonitorMissing)
        {
            Array.Clear(_targets);
            _frame.Clear();
            return;
        }

        // While a capture starts or starts again, the last colors stay.
        if (status == ScreenFrameStatus.Waiting || _frame.Timestamp == previous)
        {
            return;
        }

        _mapper.Map(_frame, _targets);
        foreach (ref var target in _targets.AsSpan())
        {
            target = Math.Max(target.R, Math.Max(target.G, target.B)) <= NearBlack ? RgbColor.Black : _colorStrength.Apply(target);
        }
    }

    // How far to go to the target, from 0 (stay) to 1 (all the way).
    private float GetShare(TimeSpan time)
    {
        var elapsed = time - (_lastTime ?? time);
        _lastTime = time;
        if (_smoothingMilliseconds <= 0)
        {
            return 1f;
        }

        return elapsed <= TimeSpan.Zero ? 0f : (float)(1.0 - Math.Exp(-elapsed.TotalMilliseconds / _smoothingMilliseconds));
    }

    private static Vector3 Approach(Vector3 shown, RgbColor target, float share)
    {
        var goal = new Vector3(target.R, target.G, target.B);
        var next = Vector3.Lerp(shown, goal, share);
        return Vector3.DistanceSquared(next, goal) < SettledDistance * SettledDistance ? goal : next;
    }

    private static RgbColor ToColor(Vector3 color) =>
        new((byte)MathF.Round(color.X), (byte)MathF.Round(color.Y), (byte)MathF.Round(color.Z));
}
