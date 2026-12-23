using System.Globalization;
using BuurmansRgb.Capture.Recovery;
using BuurmansRgb.Screen.Logging;

namespace BuurmansRgb.Capture.Logging;

// Tells when the capture of one monitor fails and when it works again, not every attempt in between.
// Never write what is on the screen, not even one colour.
internal sealed class MonitorLog(int monitorNumber, Action<string> write, TimeProvider timeProvider)
{
    internal const int MaximumLines = 200;
    internal static readonly TimeSpan Period = TimeSpan.FromHours(1);

    private readonly LimitedLog _log = new(MaximumLines, Period, timeProvider);
    private CaptureFailure? _writtenFailure;
    private bool _isWorkingWritten;
    private int _failedAttempts;
    private long _failedSince;

    public void OnFailed(CaptureFailure failure)
    {
        if (_failedAttempts == 0)
        {
            _failedSince = timeProvider.GetTimestamp();
        }

        _failedAttempts++;
        if (failure == _writtenFailure)
        {
            return;
        }

        var line = FormatLine($"{failure.Step} failed with {ErrorCodeText.Of(failure.ErrorCode)}.");
        if (_log.TryWrite(write, line))
        {
            _writtenFailure = failure;
            _isWorkingWritten = false;
        }
    }

    public void OnImage(DuplicationMethod method)
    {
        if (!_isWorkingWritten)
        {
            // Past the limit on purpose: there is at most one such line for every written failure.
            write(FormatLine(DescribeWorking(method)));
            _isWorkingWritten = true;
        }

        _writtenFailure = null;
        _failedAttempts = 0;
    }

    private string DescribeWorking(DuplicationMethod method)
    {
        if (_failedAttempts == 0)
        {
            return $"the first image came in, with {method}.";
        }

        var seconds = timeProvider.GetElapsedTime(_failedSince).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
        return $"images come in with {method}, after {_failedAttempts} failed attempts in {seconds} s.";
    }

    private string FormatLine(string message) => $"Monitor {monitorNumber}: {message}";
}
