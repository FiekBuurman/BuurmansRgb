namespace BuurmansRgb.Screen.Logging;

// Writes at most so many lines per period, so a failure that keeps coming back does not fill the log file.
public sealed class LimitedLog(int maximumLines, TimeSpan period, TimeProvider timeProvider)
{
    private readonly Lock _lock = new();
    private DateTimeOffset _periodEnd = DateTimeOffset.MinValue;
    private int _linesLeft;

    // False when the line is left out.
    public bool TryWrite(Action<string> write, string line)
    {
        lock (_lock)
        {
            var now = timeProvider.GetLocalNow();
            if (now >= _periodEnd)
            {
                _periodEnd = now + period;
                _linesLeft = maximumLines;
            }

            if (_linesLeft == 0)
            {
                return false;
            }

            _linesLeft--;
            write(line);
            if (_linesLeft == 0)
            {
                write($"Lines like these are left out until {_periodEnd:HH:mm}: {maximumLines} were written.");
            }

            return true;
        }
    }
}
