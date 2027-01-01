using BuurmansRgb.Core;

namespace BuurmansRgb.Effects.Tests;

public sealed class ColorStrengthTests
{
    private static readonly RgbColor Grass = new(110, 160, 70);

    [Theory]
    [InlineData(0, 110, 70)]
    [InlineData(ScreenLayout.DefaultColorStrength, 70, 26)]
    [InlineData(ScreenLayout.MaxColorStrength, 52, 13)]
    public void Apply_WhenStronger_LowersTheOtherChannelsAndKeepsTheHighest(int percent, byte red, byte blue)
    {
        Assert.Equal(new RgbColor(red, Grass.G, blue), new ColorStrength(percent).Apply(Grass));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(80, 80, 80)]
    [InlineData(255, 255, 255)]
    [InlineData(200, 0, 0)]
    [InlineData(0, 90, 90)]
    public void Apply_WhenThereIsNoWhiteToTakeOut_ChangesNothing(byte red, byte green, byte blue)
    {
        var color = new RgbColor(red, green, blue);

        Assert.Equal(color, new ColorStrength(ScreenLayout.MaxColorStrength).Apply(color));
    }
}
