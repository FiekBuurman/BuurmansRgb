using System.Net;

namespace BuurmansRgb.Providers.Wled.Tests;

public sealed class WledAddressTests
{
    [Theory]
    [InlineData("192.168.1.40", "192.168.1.40")]
    [InlineData("  192.168.1.40 ", "192.168.1.40")]
    [InlineData("WLED-Bureau.local", "wled-bureau.local")]
    [InlineData("wled_bureau.local", "wled_bureau.local")]
    [InlineData("http://wled-bureau.local/", "wled-bureau.local")]
    [InlineData("HTTPS://192.168.1.40/settings", "192.168.1.40")]
    [InlineData("192.168.1.40:80", "192.168.1.40")]
    [InlineData("127.0.0.1:5000", "127.0.0.1:5000")]
    [InlineData("wled", "wled")]
    public void TryNormalize_WhenGivenAnAddress_GivesTheHost(string input, string expected)
    {
        var normalized = WledAddress.TryNormalize(input, out var host);

        Assert.True(normalized);
        Assert.Equal(expected, host);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("wled bureau")]
    [InlineData("user@wled.local")]
    [InlineData("192.168.1.40:port")]
    [InlineData("http://")]
    [InlineData("192.168.140")]
    [InlineData("50")]
    [InlineData("192.168.140:8080")]
    public void TryNormalize_WhenGivenNoAddress_ReturnsFalse(string? input)
    {
        var normalized = WledAddress.TryNormalize(input, out var host);

        Assert.False(normalized);
        Assert.Null(host);
    }

    [Fact]
    public void InfoUri_WhenGivenAHost_AsksForJsonInfo()
    {
        var uri = WledAddress.InfoUri("127.0.0.1:5000");

        Assert.Equal("http://127.0.0.1:5000/json/info", uri.ToString());
    }

    [Fact]
    public async Task ResolveAsync_WhenGivenAnIpAddressWithAPort_UsesTheAddressAndTheUdpPort()
    {
        var endPoint = await WledAddress.ResolveAsync("127.0.0.1:5000", 21324, Ct);

        Assert.Equal(new IPEndPoint(IPAddress.Loopback, 21324), endPoint);
    }

    [Fact]
    public async Task ResolveAsync_WhenGivenAHostName_PrefersIpv4()
    {
        var endPoint = await WledAddress.ResolveAsync("localhost", 21324, Ct);

        Assert.Equal(new IPEndPoint(IPAddress.Loopback, 21324), endPoint);
    }
}
