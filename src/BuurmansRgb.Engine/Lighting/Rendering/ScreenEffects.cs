using BuurmansRgb.Core;
using BuurmansRgb.Effects;

namespace BuurmansRgb.Engine.Lighting;

// A ScreenSyncEffect goes on from what it showed before, so a device keeps the same one from one
// render to the next, as long as its layout and its number of LEDs stay. With another layout it
// starts from the shown colors. Not thread-safe: LightingController uses it under its lock.
internal sealed class ScreenEffects(IScreenFrameSource source)
{
    private readonly Dictionary<string, Player> _players = new(StringComparer.Ordinal);

    public IEffect EffectOf(RgbDevice device, ScreenLayout layout)
    {
        var hasSameLeds = _players.TryGetValue(device.Id, out var player) && player.LedCount == device.LedCount;
        if (hasSameLeds && player.Layout == layout)
        {
            return player.Effect;
        }

        var effect = hasSameLeds
            ? new ScreenSyncEffect(source, layout, player.Effect)
            : new ScreenSyncEffect(source, layout, device.LedCount);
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
