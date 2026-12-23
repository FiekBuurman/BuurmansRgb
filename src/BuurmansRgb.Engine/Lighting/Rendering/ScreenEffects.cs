using BuurmansRgb.Core;
using BuurmansRgb.Effects;

namespace BuurmansRgb.Engine.Lighting;

// A ScreenSyncEffect goes on from what it showed before, so a device keeps the same one from one
// render to the next, as long as its layout and its number of LEDs stay. Not thread-safe:
// LightingController uses it under its lock.
internal sealed class ScreenEffects(IScreenFrameSource source)
{
    private readonly Dictionary<string, Player> _players = new(StringComparer.Ordinal);

    public IEffect EffectOf(RgbDevice device, ScreenLayout layout)
    {
        if (_players.TryGetValue(device.Id, out var player) && player.Layout == layout && player.LedCount == device.LedCount)
        {
            return player.Effect;
        }

        var effect = new ScreenSyncEffect(source, layout, device.LedCount);
        _players[device.Id] = new Player(layout, device.LedCount, effect);
        return effect;
    }

    public void ForgetExcept(IReadOnlyCollection<string> deviceIds)
    {
        foreach (var deviceId in _players.Keys.Except(deviceIds).ToArray())
        {
            _players.Remove(deviceId);
        }
    }

    private readonly record struct Player(ScreenLayout Layout, int LedCount, ScreenSyncEffect Effect);
}
