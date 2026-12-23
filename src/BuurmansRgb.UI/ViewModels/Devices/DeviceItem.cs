using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.UI.Resources;

namespace BuurmansRgb.UI.ViewModels;

// A null DeviceId and Type stand for "all devices". TypeName is null for a type without a Dutch
// name in Strings.resx ("DeviceType_<type>") yet. Group is the heading the list shows the device
// under, such as the simulated devices; "all devices" has none. LocationLabel tells twins apart
// (DeviceLocationLabels) and shows under the device; LocationToolTip holds the whole location.
// LacksDirectMode warns that the device may not show the colors (DeviceInfo.HasDirectMode).
// IsSimulated is true for a device of Providers.Simulated, not of OpenRGB. IsWled is true for a
// WLED, also the simulated one.
public sealed record DeviceItem(
    string? DeviceId,
    string Name,
    string Details,
    DeviceType? Type = null,
    string? TypeName = null,
    string? Group = null,
    string? LocationLabel = null,
    string? LocationToolTip = null,
    bool LacksDirectMode = false,
    bool IsSimulated = false,
    bool IsWled = false)
{
    public bool ShowsLocationLabel => LocationLabel is not null;

    // A WLED the user added gets Weghalen on its card; the simulated one follows its switch on
    // Instellingen instead.
    public bool CanRemove => IsWled && !IsSimulated;

    // The name with the location label, so twins such as the RAM sticks of a kit stay apart where
    // only one line fits, such as in the lamp choice.
    public string DisplayName => LocationLabel is null ? Name : UiText.Format(Strings.DeviceDetailsWithType, Name, LocationLabel);

    // The tooltip of its card on Apparaten: the whole name, which a narrow card cuts off, and under
    // it the whole location, if OpenRGB gave one.
    public string CardToolTip => LocationToolTip is null ? Name : $"{Name}{Environment.NewLine}{LocationToolTip}";

    // What a screen reader says after the name: the short texts the list shows under it.
    public string? AccessibleHelpText => LacksDirectMode
        ? (LocationLabel is null ? Strings.NoDirectModeWarning : $"{LocationLabel}. {Strings.NoDirectModeWarning}")
        : LocationLabel;

    public static DeviceItem AllDevices(int deviceCount) =>
        new(null, Strings.AllDevices, deviceCount == 1 ? Strings.AllDevicesDetailsOne : UiText.Format(Strings.AllDevicesDetails, deviceCount));

    public static DeviceItem For(DeviceInfo device, string? locationLabel = null)
    {
        var typeName = TypeNameOf(device.Type);
        var leds = LedLineOf(device);
        var details = typeName is null ? leds : UiText.Format(Strings.DeviceDetailsWithType, typeName, leds);
        var simulated = device.Source == DeviceSource.Simulated;
        var group = device.IsWled && !simulated ? Strings.WledGroup : UiText.Lookup("DeviceSource", device.Source);
        return new(device.Id, device.Name, details, device.Type, typeName, group,
            locationLabel, ToolTipOf(device.Location), !device.HasDirectMode, simulated, device.IsWled);
    }

    // The number of LEDs, with the zones when there are more: "92 LED's in 2 zones", "60 LED's" or
    // "1 LED"; Details puts the type before it, the card of a device on Kleur shows it as it is.
    public static string LedLineOf(DeviceInfo device) => device.Zones.Count > 1
        ? UiText.Format(Strings.LedCountInZones, device.LedCount, device.Zones.Count)
        : UiText.LedCount(device.LedCount);

    // A screen reader names a ComboBox item, such as in the lamp choice, by its ToString.
    public override string ToString() => DisplayName;

    private static string? TypeNameOf(DeviceType type) => UiText.Lookup("DeviceType", type);

    private static string? ToolTipOf(DeviceLocation? location) => location switch
    {
        null => null,
        { Address: { } address } => UiText.Format(Strings.DeviceLocationToolTipWithAddress, location.Port, address),
        _ => UiText.Format(Strings.DeviceLocationToolTip, location.Port),
    };
}
