using BuurmansRgb.Contracts;
using BuurmansRgb.UI.Resources;

namespace BuurmansRgb.UI.ViewModels;

// A grey card on Apparaten for a WLED the user added that does not answer now. It is not one of the
// devices, so it has no switch, counts not in "x van y aan" and is not on Kleur; only Weghalen,
// by Host, as it may never have told its id.
public sealed record UnreachableWledItem(string Host, string Name)
{
    public string Details => UiText.Format(Strings.WledUnreachableDetails, Host);

    public string RemoveAccessibleName => UiText.Format(Strings.WledRemoveAccessibleName, Name);

    public static UnreachableWledItem For(WledDeviceInfo wled) => new(wled.Host, wled.Name);
}
