using BuurmansRgb.Contracts;
using BuurmansRgb.UI.Services;

namespace BuurmansRgb.UI.Tests;

public sealed class FoundWledTests
{
    private const string Id = "wled:a842e3010203";
    private const string OtherId = "wled:a842e3040506";

    private static readonly FoundWled Bureau = new("wled-bureau.local", "192.168.1.50", Id);

    [Theory]
    [InlineData("wled-anders.local", Id, true)]
    [InlineData("192.168.1.99", Id, true)]
    [InlineData("wled-bureau.local", null, true)]
    [InlineData("WLED-Bureau.local", null, true)]
    [InlineData("192.168.1.50", null, true)]
    [InlineData("192.168.1.51", null, false)]
    [InlineData("192.168.1.50", OtherId, false)]
    public void IsSameAs_AnAddedWled_LooksAtTheIdFirstAndThenAtBothAddresses(string host, string? id, bool isSame)
    {
        Assert.Equal(isSame, Bureau.IsSameAs(new WledDeviceInfo(host, id, "WLED", 0, id is not null)));
    }

    [Fact]
    public void IsSameAs_WhenBothMissAnAddress_IsNotTheSame()
    {
        var one = new FoundWled(null, "192.168.1.50", null);
        var other = new FoundWled(null, "192.168.1.51", null);

        Assert.False(one.IsSameAs(other));
    }
}
