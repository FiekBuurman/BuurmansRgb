using BuurmansRgb.UI.Resources;
using BuurmansRgb.UI.Services;

namespace BuurmansRgb.UI.ViewModels;

public sealed record FoundWledItem(string Name, string Address)
{
    private const string LocalSuffix = ".local";

    public string AddAccessibleName => UiText.Format(Strings.WledAddFoundAccessibleName, Name);

    public static FoundWledItem For(FoundWled wled, bool savesName)
    {
        var name = wled.Host ?? wled.IpAddress ?? string.Empty;
        return new FoundWledItem(
            name.EndsWith(LocalSuffix, StringComparison.OrdinalIgnoreCase) ? name[..^LocalSuffix.Length] : name,
            savesName ? name : wled.IpAddress ?? name);
    }
}
