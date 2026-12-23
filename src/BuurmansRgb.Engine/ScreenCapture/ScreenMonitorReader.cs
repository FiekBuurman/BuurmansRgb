using BuurmansRgb.Core;
using BuurmansRgb.Engine.Resources;
using BuurmansRgb.Screen.Monitors;

namespace BuurmansRgb.Engine.ScreenCapture;

internal static class ScreenMonitorReader
{
    // Null when Windows does not tell which monitors there are.
    public static IReadOnlyList<ScreenMonitor>? Read() =>
        DisplayTargetReader.GetTargets() is { } targets ? ToMonitors(targets) : null;

    // The main monitor first. Two of the same kind get a number, in an order that stays the same.
    internal static IReadOnlyList<ScreenMonitor> ToMonitors(IReadOnlyList<DisplayTarget> targets)
    {
        var mainPath = targets.FirstOrDefault(target => target.IsMain)?.DevicePath;
        var monitors = new List<ScreenMonitor>();
        var countPerName = new Dictionary<string, int>();
        foreach (var target in targets.OrderBy(target => target.DevicePath, StringComparer.OrdinalIgnoreCase))
        {
            var name = ReadableName(target);
            var number = countPerName.GetValueOrDefault(name) + 1;
            countPerName[name] = number;
            var uniqueName = number == 1 ? name : $"{name} ({number})";
            monitors.Add(new ScreenMonitor(target.DevicePath, uniqueName, target.DevicePath == mainPath));
        }

        return [.. monitors.OrderByDescending(monitor => monitor.IsMain)];
    }

    private static string ReadableName(DisplayTarget target) =>
        target.Name ?? (target.IsBuiltIn ? Strings.ScreenMonitorBuiltIn : Strings.ScreenMonitorUnnamed);
}
