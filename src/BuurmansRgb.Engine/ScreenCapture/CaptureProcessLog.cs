using System.Diagnostics;
using BuurmansRgb.Screen.Logging;

namespace BuurmansRgb.Engine.ScreenCapture;

internal sealed class CaptureProcessLog(TimeProvider timeProvider)
{
    internal const int MaximumLines = 2000;
    internal static readonly TimeSpan Period = TimeSpan.FromHours(1);

    private readonly LimitedLog _log = new(MaximumLines, Period, timeProvider);

    public void Information(string line) => _log.TryWrite(text => Trace.TraceInformation(text), line);

    public void Warning(string line) => _log.TryWrite(text => Trace.TraceWarning(text), line);

    public void Error(Exception exception) => _log.TryWrite(text => Trace.TraceError(text), exception.ToString());
}
