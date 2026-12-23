using BuurmansRgb.Engine.ScreenCapture;
using Microsoft.Extensions.Time.Testing;

namespace BuurmansRgb.Engine.Tests;

public sealed class CaptureProcessLogTests
{
    private readonly CaptureProcessLog _log = new(new FakeTimeProvider());

    [Fact]
    public void Information_WhenTwoMonitorsFillTheirOwnLimit_WritesEveryLine()
    {
        // Arrange: per monitor at most 200 failures and as many recoveries.
        const string line = "Line of one of two busy monitors.";
        const int lines = 2 * 400;
        using var trace = new TraceCapture();

        // Act
        for (var number = 0; number < lines; number++)
        {
            _log.Information(line);
        }

        // Assert
        Assert.Equal(lines, trace.Messages.Count(message => message == line));
    }
}
