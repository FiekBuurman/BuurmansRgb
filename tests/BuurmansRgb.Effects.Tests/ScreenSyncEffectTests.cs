using BuurmansRgb.Core;

namespace BuurmansRgb.Effects.Tests;

public sealed class ScreenSyncEffectTests
{
    private const int LedCount = 20;

    private static readonly ScreenLayout Layout = new() { MonitorId = "left", Smoothing = 150 };
    private static readonly TimeSpan LongAfter = TimeSpan.FromSeconds(10);

    private readonly FakeScreenFrameSource _source = new();
    private readonly RgbColor[] _leds = new RgbColor[LedCount];

    [Fact]
    public void Render_AfterTheTimeConstant_IsTwoThirdsOnTheWay()
    {
        // Arrange
        var effect = CreateEffect(Layout);
        _source.Show("left", RgbColor.White);
        effect.Render(_leds, TimeSpan.Zero);

        // Act
        effect.Render(_leds, TimeSpan.FromMilliseconds(150));

        // Assert
        Assert.All(_leds, led => Assert.Equal(new RgbColor(161, 161, 161), led));
    }

    [Fact]
    public void Render_WhateverTheFrameRate_IsAsFarAtTheSameTime()
    {
        // Arrange
        var slow = CreateEffect(Layout);
        var fast = CreateEffect(Layout);
        var fastLeds = new RgbColor[LedCount];
        _source.Show("left", RgbColor.White);
        slow.Render(_leds, TimeSpan.Zero);

        // Act
        slow.Render(_leds, TimeSpan.FromMilliseconds(100));
        for (var milliseconds = 0; milliseconds <= 100; milliseconds += 10)
        {
            fast.Render(fastLeds, TimeSpan.FromMilliseconds(milliseconds));
        }

        // Assert
        RgbAssert.Close(_leds, fastLeds);
    }

    [Fact]
    public void Render_WhenTheTimeDidNotPass_StaysTheSame()
    {
        // Arrange
        var effect = CreateEffect(Layout);
        ShowSettled(effect, Red);
        _source.Show("left", Blue);

        // Act
        effect.Render(_leds, LongAfter);

        // Assert
        Assert.All(_leds, led => Assert.Equal(Red, led));
    }

    [Fact]
    public void Render_WhenSmoothingIsOff_ShowsTheImageAtOnce()
    {
        var effect = CreateEffect(Layout with { Smoothing = 0 });
        _source.Show("left", Red);

        effect.Render(_leds, TimeSpan.Zero);

        Assert.All(_leds, led => Assert.Equal(Red, led));
    }

    [Theory]
    [InlineData(12, 0)]
    [InlineData(13, 13)]
    public void Render_WhenTheImageIsNearBlack_IsBlack(byte shown, byte expected)
    {
        var effect = CreateEffect(Layout);

        ShowSettled(effect, new RgbColor(shown, shown, shown));

        Assert.All(_leds, led => Assert.Equal(new RgbColor(expected, expected, expected), led));
    }

    [Theory]
    [InlineData(0, 110, 70)]
    [InlineData(ScreenLayout.DefaultColorStrength, 70, 26)]
    public void Render_WhenTheImageHasAMixedColor_FollowsTheColorStrength(int strength, byte red, byte blue)
    {
        var effect = CreateEffect(Layout with { ColorStrength = strength });

        ShowSettled(effect, new RgbColor(110, 160, 70));

        Assert.All(_leds, led => Assert.Equal(new RgbColor(red, 160, blue), led));
    }

    [Fact]
    public void Render_WhenTwoMonitorsShowSomethingElse_FollowsItsOwn()
    {
        // Arrange
        var effect = CreateEffect(Layout with { MonitorId = "right" });
        _source.Show("right", Blue);

        // Act
        ShowSettled(effect, Red);

        // Assert
        Assert.All(_leds, led => Assert.Equal(Blue, led));
    }

    [Fact]
    public void Render_WhenNoImageIsThereYet_IsBlack()
    {
        var effect = CreateEffect(Layout);
        _leds.AsSpan().Fill(Red);

        effect.Render(_leds, TimeSpan.Zero);

        Assert.All(_leds, led => Assert.Equal(RgbColor.Black, led));
    }

    [Fact]
    public void Render_WhenTheCaptureStartsAgain_KeepsTheLastColors()
    {
        // Arrange
        var effect = CreateEffect(Layout);
        ShowSettled(effect, Red);
        _source.Forget("left");

        // Act
        effect.Render(_leds, LongAfter * 2);

        // Assert
        Assert.All(_leds, led => Assert.Equal(Red, led));
    }

    [Fact]
    public void Render_WhenTheMonitorIsGone_FadesToBlackAndContinuesWhenItIsBack()
    {
        // Arrange
        var effect = CreateEffect(Layout);
        ShowSettled(effect, Red);
        var monitors = _source.Monitors;

        // Act
        _source.SetMonitors();
        effect.Render(_leds, LongAfter * 2);
        var whileGone = _leds[0];
        _source.SetMonitors([.. monitors]);
        effect.Render(_leds, LongAfter * 3);

        // Assert
        Assert.Equal(RgbColor.Black, whileGone);
        Assert.All(_leds, led => Assert.Equal(Red, led));
    }

    [Fact]
    public void Render_WhenTheImageChanges_AllocatesNothing()
    {
        // Arrange
        var effect = CreateEffect(Layout);
        ShowSettled(effect, Red);
        _source.Show("left", Blue);

        // Act
        var allocated = Allocations.During(() =>
        {
            for (var frame = 1; frame <= 30; frame++)
            {
                effect.Render(_leds, LongAfter + TimeSpan.FromMilliseconds(33 * frame));
            }
        });

        // Assert
        Assert.Equal(0, allocated);
        Assert.True(_leds[0].B > 200);
    }

    private ScreenSyncEffect CreateEffect(ScreenLayout layout) => new(_source, layout, LedCount);

    private void ShowSettled(ScreenSyncEffect effect, RgbColor color)
    {
        _source.Show("left", color);
        effect.Render(_leds, TimeSpan.Zero);
        effect.Render(_leds, LongAfter);
    }
}
