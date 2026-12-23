using BuurmansRgb.Screen.Logging;
using Microsoft.Extensions.Time.Testing;

namespace BuurmansRgb.Screen.Tests.Logging;

public sealed class LimitedLogTests
{
    private static readonly TimeSpan Period = TimeSpan.FromHours(1);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 24, 10, 30, 0, TimeSpan.Zero));
    private readonly List<string> _lines = [];
    private readonly LimitedLog _log;

    public LimitedLogTests()
    {
        _log = new LimitedLog(maximumLines: 2, Period, _time);
    }

    [Fact]
    public void TryWrite_WhenThereAreTooManyLines_LeavesOutTheRestAndSaysSo()
    {
        var isWritten = new[] { "one", "two", "three", "four" }.Select(line => _log.TryWrite(_lines.Add, line)).ToList();

        Assert.Equal([true, true, false, false], isWritten);
        Assert.Equal(["one", "two", "Lines like these are left out until 11:30: 2 were written."], _lines);
    }

    [Fact]
    public void TryWrite_WhenThePeriodIsOver_WritesAgain()
    {
        _log.TryWrite(_lines.Add, "one");
        _log.TryWrite(_lines.Add, "two");
        _time.Advance(Period);

        var isWritten = _log.TryWrite(_lines.Add, "three");

        Assert.True(isWritten);
        Assert.Equal("three", _lines.Last());
    }
}
