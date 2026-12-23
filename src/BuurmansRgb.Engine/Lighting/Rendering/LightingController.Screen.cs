using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.Effects;

namespace BuurmansRgb.Engine.Lighting;

// The screen effect: only a WLED shows it, and only the monitors it follows are captured, while
// such a device is on and nothing is paused. Another device with this effect, such as in a scene
// that was edited by hand, shows its own color.
internal sealed partial class LightingController
{
    private readonly IScreenFrameSource? _screenFrames;
    private readonly ScreenEffects? _screenEffects;

    private bool ShowsScreen(DeviceLighting lighting, RgbDevice device) =>
        lighting.On && lighting.EffectId == EffectIds.Screen && device.IsWled && _screenFrames is not null;

    private IEffect ScreenEffectLocked(DeviceLighting lighting, RgbDevice device) =>
        ShowsScreen(lighting, device)
            ? _screenEffects!.EffectOf(device, lighting.Screen ?? ScreenLayout.Default)
            : new StaticEffect(lighting.Color);

    private void FollowScreensLocked()
    {
        if (_screenFrames is null)
        {
            return;
        }

        var deviceIds = new HashSet<string>(StringComparer.Ordinal);
        var monitorIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var output in _outputs.All)
        {
            var lighting = _lighting.Get(output.Device.Id);
            if (ShowsScreen(lighting, output.Device))
            {
                deviceIds.Add(output.Device.Id);
                monitorIds.Add((lighting.Screen ?? ScreenLayout.Default).MonitorId);
            }
        }

        _screenEffects!.ForgetExcept(deviceIds);
        _screenFrames.Follow(_disposed || _pause != PauseReasons.None ? [] : monitorIds, _framesPerSecond);
    }
}
