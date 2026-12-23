namespace BuurmansRgb.Core;

public sealed record ScreenMonitor(string Id, string Name, bool IsMain)
{
    // Follows whichever monitor is the main one in Windows.
    public const string MainId = "";
}
