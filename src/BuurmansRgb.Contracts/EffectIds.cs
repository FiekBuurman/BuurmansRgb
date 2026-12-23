namespace BuurmansRgb.Contracts;

public static class EffectIds
{
    public const string Static = "static";

    public const string Breathing = "breathing";

    public const string Rainbow = "rainbow";

    public const string Wave = "wave";

    public const string ColorLoop = "color-loop";

    public const string Twinkle = "twinkle";

    public const string Comet = "comet";

    public const string Scanner = "scanner";

    public const string Fire = "fire";

    public const string PerLed = "per-led";

    public const string Screen = "screen";

    // The effects that move, so their speed matters (EffectTraits.IsAnimated). EffectCatalogTests
    // keeps this in line with the effects themselves.
    public static bool IsAnimated(string? effectId) => EffectTraits.Of(effectId).IsAnimated;

    // Whether the effect shows the color of the device (EffectTraits.UsesDeviceColor). An effect
    // the app does not know yet is taken to use it, so it keeps the button. EffectCatalogTests
    // keeps this in line with the effects themselves.
    public static bool UsesDeviceColor(string? effectId) => EffectTraits.Of(effectId).UsesDeviceColor;
}
