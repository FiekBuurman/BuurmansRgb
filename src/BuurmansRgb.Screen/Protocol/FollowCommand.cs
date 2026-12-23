using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace BuurmansRgb.Screen.Protocol;

// One line of text from the engine to the capture process: follow, frames per second, slot=monitor, ...
public sealed record FollowCommand(int FramesPerSecond, IReadOnlyDictionary<byte, string> Monitors)
{
    private const string Name = "follow";
    private const char Separator = '\t';
    private const char SlotSeparator = '=';
    private const int FixedPartCount = 2;
    private const int MaximumFramesPerSecond = 60;

    public string ToLine()
    {
        var monitors = Monitors
            .OrderBy(monitor => monitor.Key)
            .Select(monitor => string.Create(CultureInfo.InvariantCulture, $"{monitor.Key}{SlotSeparator}{monitor.Value}"));
        var framesPerSecond = FramesPerSecond.ToString(CultureInfo.InvariantCulture);
        return string.Join(Separator, [Name, framesPerSecond, .. monitors]);
    }

    public static bool TryParse(string line, [NotNullWhen(true)] out FollowCommand? command)
    {
        command = null;
        var parts = line.Split(Separator);
        if (parts.Length < FixedPartCount
            || parts[0] != Name
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var framesPerSecond)
            || framesPerSecond is < 1 or > MaximumFramesPerSecond)
        {
            return false;
        }

        var monitors = new Dictionary<byte, string>();
        foreach (var part in parts.Skip(FixedPartCount))
        {
            var separatorIndex = part.IndexOf(SlotSeparator);
            if (separatorIndex < 0
                || !byte.TryParse(part.AsSpan(0, separatorIndex), NumberStyles.None, CultureInfo.InvariantCulture, out var slot)
                || separatorIndex == part.Length - 1
                || !monitors.TryAdd(slot, part[(separatorIndex + 1)..]))
            {
                return false;
            }
        }

        command = new FollowCommand(framesPerSecond, monitors);
        return true;
    }
}
