using BuurmansRgb.Screen.Monitors;

namespace BuurmansRgb.UI.Services;

// The number of a screen and where it goes, in physical pixels: at the bottom left, as large on a
// monitor of 4K at 200 % as on one of full HD at 100 %.
internal sealed record MonitorNumberPlace(string Text, DisplayArea Area)
{
    private const int HeightPerNumber = 4;
    private const int HeightPerMargin = 20;
    private const string Separator = " | ";

    // Mirrored monitors show the same picture, so they share one place with both numbers.
    public static IReadOnlyList<MonitorNumberPlace> Of(IReadOnlyList<string> monitorIds, IReadOnlyList<DisplayTarget> targets, Func<string, DisplayArea?> findArea)
    {
        var places = new List<MonitorNumberPlace>();
        var numbered = monitorIds
            .Select((id, index) => (Number: index + 1, Target: targets.FirstOrDefault(target => string.Equals(target.DevicePath, id, StringComparison.OrdinalIgnoreCase))))
            .Where(monitor => monitor.Target is not null);
        foreach (var screen in numbered.GroupBy(monitor => monitor.Target!.GdiDeviceName, monitor => monitor.Number))
        {
            if (findArea(screen.Key) is { } area)
            {
                places.Add(new MonitorNumberPlace(string.Join(Separator, screen), PlaceIn(area, screen.Count())));
            }
        }

        return places;
    }

    private static DisplayArea PlaceIn(DisplayArea screen, int numberCount)
    {
        var height = screen.Height / HeightPerNumber;
        var margin = screen.Height / HeightPerMargin;
        var width = Math.Min(height * numberCount, screen.Width - (2 * margin));
        return new DisplayArea(screen.X + margin, screen.Y + screen.Height - margin - height, width, height);
    }
}
