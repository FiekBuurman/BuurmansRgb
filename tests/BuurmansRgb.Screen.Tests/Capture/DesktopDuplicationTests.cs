using BuurmansRgb.Capture;

namespace BuurmansRgb.Screen.Tests.Capture;

public sealed class DesktopDuplicationTests
{
    private const int Unsupported = unchecked((int)0x887A0004);
    private const int InvalidCall = unchecked((int)0x887A0001);
    private const int InvalidArgument = unchecked((int)0x80070057);

    [Theory]
    [InlineData(Unsupported, true)]
    [InlineData(InvalidCall, true)]
    [InlineData(InvalidArgument, true)]
    [InlineData(FakeMonitorCapture.AccessDenied, false)]
    [InlineData(0, false)]
    public void ShouldTryOlderMethod_WhenTheNewerOneAnswers_DependsOnTheError(int errorCode, bool expected)
    {
        Assert.Equal(expected, DesktopDuplication.ShouldTryOlderMethod(errorCode));
    }
}
