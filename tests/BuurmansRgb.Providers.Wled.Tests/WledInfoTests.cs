using System.Text;

namespace BuurmansRgb.Providers.Wled.Tests;

public sealed class WledInfoTests
{
    private const string Info = """
        {"ver":"0.15.0","leds":{"count":120,"rgbw":false},"name":"WLED-Bureau","udpport":21325,"mac":"a4cf12fdaeb0","brand":"WLED"}
        """;

    [Fact]
    public void TryParse_WhenGivenTheInfoOfAWled_ReadsNameMacLedCountPortAndVersion()
    {
        var parsed = WledInfo.TryParse(Encoding.UTF8.GetBytes(Info), out var info);

        Assert.True(parsed);
        Assert.Equal(new WledInfo("WLED-Bureau", "a4cf12fdaeb0", 120, 21325, "0.15.0"), info);
    }

    [Fact]
    public void DeviceId_WhenParsed_IsWledAndTheMac()
    {
        WledInfo.TryParse(Encoding.UTF8.GetBytes(Info), out var info);

        Assert.Equal("wled:a4cf12fdaeb0", info!.DeviceId);
    }

    [Fact]
    public void TryParse_WhenTheMacHasColonsAndCapitals_WritesItWithout()
    {
        var parsed = WledInfo.TryParse(Encoding.UTF8.GetBytes("""{"mac":"A4:CF:12:FD:AE:B0","leds":{"count":1}}"""), out var info);

        Assert.True(parsed);
        Assert.Equal("a4cf12fdaeb0", info!.Mac);
    }

    [Fact]
    public void TryParse_WhenNameAndPortAreMissing_TakesWledAndTheDefaultPort()
    {
        var parsed = WledInfo.TryParse(Encoding.UTF8.GetBytes("""{"mac":"a4cf12fdaeb0","leds":{"count":30},"udpport":0}"""), out var info);

        Assert.True(parsed);
        Assert.Equal(("WLED", 21324, (string?)null), (info!.Name, info.UdpPort, info.Version));
    }

    [Theory]
    [InlineData("""{"leds":{"count":30}}""")]
    [InlineData("""{"mac":"nomac","leds":{"count":30}}""")]
    [InlineData("""{"mac":"a4cf12fdaeb0"}""")]
    [InlineData("""{"mac":"a4cf12fdaeb0","leds":{"count":0}}""")]
    [InlineData("""{"mac":"a4cf12fdaeb0","leds":{"count":"30"}}""")]
    [InlineData("""[1,2,3]""")]
    [InlineData("""<html>Not a WLED</html>""")]
    [InlineData("")]
    public void TryParse_WhenTheAnswerIsNoWled_ReturnsFalse(string json)
    {
        var parsed = WledInfo.TryParse(Encoding.UTF8.GetBytes(json), out var info);

        Assert.False(parsed);
        Assert.Null(info);
    }
}
