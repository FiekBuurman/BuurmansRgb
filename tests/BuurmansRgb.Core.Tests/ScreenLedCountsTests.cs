namespace BuurmansRgb.Core.Tests;

public sealed class ScreenLedCountsTests
{
    [Fact]
    public void Spread_WhenThereAreHundredLeds_FollowsTheShapeOfTheMonitor()
    {
        Assert.Equal(new ScreenLedCounts(Top: 32, Right: 18, Bottom: 32, Left: 18), ScreenLedCounts.Spread(100));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(61)]
    [InlineData(299)]
    public void Spread_WhateverTheCount_GivesEveryLedOnePlace(int ledCount)
    {
        var leds = ScreenLedCounts.Spread(ledCount);

        Assert.Equal(ledCount, leds.Top + leds.Right + leds.Bottom + leds.Left);
        Assert.True(leds is { Top: >= 0, Right: >= 0, Bottom: >= 0, Left: >= 0 });
    }
}
