using BuurmansRgb.Screen.Protocol;

namespace BuurmansRgb.Screen.Tests.Protocol;

public sealed class FollowCommandTests
{
    [Fact]
    public void TryParse_WhenLineCameFromToLine_GivesTheSameCommand()
    {
        var monitors = new Dictionary<byte, string>
        {
            [0] = @"\\?\DISPLAY#ABC1234#5&1a2b&0&UID4352#{e6f07b5f}",
            [7] = "with=sign",
        };

        var isParsed = FollowCommand.TryParse(new FollowCommand(30, monitors).ToLine(), out var command);

        Assert.True(isParsed);
        Assert.Equal(30, command!.FramesPerSecond);
        Assert.Equal(monitors, command.Monitors);
    }

    [Theory]
    [InlineData("")]
    [InlineData("follow")]
    [InlineData("stop\t30")]
    [InlineData("follow\t0")]
    [InlineData("follow\t61")]
    [InlineData("follow\t30\tleft")]
    [InlineData("follow\t30\t0=")]
    [InlineData("follow\t30\t256=left")]
    [InlineData("follow\t30\t0=left\t0=right")]
    public void TryParse_WhenLineIsWrong_ReturnsFalse(string line)
    {
        Assert.False(FollowCommand.TryParse(line, out _));
    }
}
