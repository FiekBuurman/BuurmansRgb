using BuurmansRgb.Core;
using BuurmansRgb.Providers.Simulated.Resources;

namespace BuurmansRgb.Providers.Simulated;

// Resized zones keep their length until the provider is made again, so after a restart of the
// engine they are back to their first length. Searching again finds the same devices, as they
// never go away; it reports the list anew.
public sealed class SimulatedDeviceProvider : IResizableDeviceProvider, IRescannableDeviceProvider
{
    private static readonly IReadOnlyList<RgbDevice> InitialDevices =
    [
        Simulated("simulated-strip", Strings.StripName, DeviceType.LedStrip, [Resizable("Strip", Strings.ZoneStrip, 30, 1, 60)]),
        Simulated("simulated-fan", Strings.FanName, DeviceType.Fan, [Fixed("Ring", Strings.ZoneRing, 12)]),

        // A full-size US keyboard: the main keys, the arrow block and the number pad, one LED per
        // key, with the key names OpenRGB gives such a keyboard (without its "Key: " prefix).
        Simulated("simulated-keyboard", Strings.KeyboardName, DeviceType.Keyboard,
        [
            Fixed("Keys", Strings.ZoneKeys, 104) with
            {
                Matrix = KeyMap(
                    "#.############..###.....",
                    "##############..###.####",
                    "##############..###.####",
                    "############.#......###.",
                    "###########..#...#..####",
                    "###...#...####..###.#.#."),
                LedNames =
                [
                    "Escape", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
                    "Print Screen", "Scroll Lock", "Pause/Break",
                    "`", "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=", "Backspace",
                    "Insert", "Home", "Page Up", "Num Lock", "Number Pad /", "Number Pad *", "Number Pad -",
                    "Tab", "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", "[", "]", "\\",
                    "Delete", "End", "Page Down", "Number Pad 7", "Number Pad 8", "Number Pad 9", "Number Pad +",
                    "Caps Lock", "A", "S", "D", "F", "G", "H", "J", "K", "L", ";", "'", "Enter",
                    "Number Pad 4", "Number Pad 5", "Number Pad 6",
                    "Left Shift", "Z", "X", "C", "V", "B", "N", "M", ",", ".", "/", "Right Shift",
                    "Up Arrow", "Number Pad 1", "Number Pad 2", "Number Pad 3", "Number Pad Enter",
                    "Left Control", "Left Windows", "Left Alt", "Space", "Right Alt", "Right Windows", "Menu", "Right Control",
                    "Left Arrow", "Down Arrow", "Right Arrow", "Number Pad 0", "Number Pad .",
                ],
            },
        ]),

        // Like a real board in OpenRGB: LEDs on the board, a 12 V header that counts as one LED,
        // and an addressable header that has no LEDs until its length is set.
        Simulated("simulated-motherboard", Strings.MotherboardName, DeviceType.Motherboard,
        [
            Fixed("Mainboard", Strings.ZoneMainboard, 6),
            Fixed("RGB header", Strings.ZoneRgbHeader, 1),
            Resizable("ARGB header", Strings.ZoneArgbHeader, 0, 0, 120),
        ]),

        // OpenRGB lists every RAM stick as a device of its own.
        Simulated("simulated-ram-1", Strings.Ram1Name, DeviceType.Ram, [Fixed("DRAM", Strings.ZoneDram, 8)]),
        Simulated("simulated-ram-2", Strings.Ram2Name, DeviceType.Ram, [Fixed("DRAM", Strings.ZoneDram, 8)]),

        // A graphics card with a light bar along its side and a lit logo.
        Simulated("simulated-gpu", Strings.GpuName, DeviceType.Gpu,
        [
            Fixed("Light bar", Strings.ZoneLightBar, 12),
            Fixed("Logo", Strings.ZoneLogo, 1),
        ]),

        // A fan with a ring on each side; OpenRGB lists such rings as zones of their own.
        Simulated("simulated-fan-dual", Strings.DualRingFanName, DeviceType.Fan,
        [
            Fixed("Inner ring", Strings.ZoneInnerRing, 8),
            Fixed("Outer ring", Strings.ZoneOuterRing, 12),
        ]),

        // A controller with two addressable channels: one with a strip on it, one still empty.
        Simulated("simulated-argb", Strings.ArgbName, DeviceType.LedStrip,
        [
            Resizable("ARGB 1", Strings.ZoneArgb1, 20, 0, 60),
            Resizable("ARGB 2", Strings.ZoneArgb2, 0, 0, 60),
        ]),

        Simulated("simulated-case", Strings.CaseName, DeviceType.Case, [Fixed("Front panel", Strings.ZoneFrontPanel, 10)]),

        // A mouse with a lit logo and scroll wheel and a strip along each side.
        Simulated("simulated-mouse", Strings.MouseName, DeviceType.Mouse,
        [
            Fixed("Logo", Strings.ZoneLogo, 1),
            Fixed("Scroll wheel", Strings.ZoneScrollWheel, 1),
            Fixed("Left side", Strings.ZoneLeftSide, 5),
            Fixed("Right side", Strings.ZoneRightSide, 5),
        ]),

        // A headset with one LED on each ear cup.
        Simulated("simulated-headset", Strings.HeadsetName, DeviceType.Headset,
        [
            Fixed("Left ear cup", Strings.ZoneLeftEarCup, 1),
            Fixed("Right ear cup", Strings.ZoneRightEarCup, 1),
        ]),

        Simulated("simulated-wled", Strings.WledName, DeviceType.LedStrip, [Fixed("Strip", Strings.ZoneStrip, 100)]) with { IsWled = true },
    ];

    private readonly Lock _gate = new();
    private readonly Dictionary<string, RgbColor[]> _leds = InitialDevices.ToDictionary(device => device.Id, device => new RgbColor[device.LedCount]);
    private IReadOnlyList<RgbDevice> _devices = InitialDevices;

    public string Name => "Simulated";

    public event EventHandler? DevicesChanged;

    public Task<IReadOnlyList<RgbDevice>> DiscoverAsync(CancellationToken ct)
    {
        lock (_gate)
        {
            return Task.FromResult(_devices);
        }
    }

    // Right after a resize the engine may send colors for the old length once more, before it has
    // the new device list; those are skipped. An unknown device is ignored, as IDynamicDeviceProvider
    // asks; the simulated devices never go away, so that only happens with a wrong id.
    public void SetLeds(string deviceId, ReadOnlySpan<RgbColor> colors)
    {
        lock (_gate)
        {
            if (_leds.TryGetValue(deviceId, out var buffer) && colors.Length == buffer.Length)
            {
                colors.CopyTo(buffer);
            }
        }
    }

    // A copy, so a resize or the next SetLeds cannot change it while the caller reads it.
    public RgbColor[] GetLeds(string deviceId)
    {
        lock (_gate)
        {
            return [.. GetBufferLocked(deviceId)];
        }
    }

    // The LEDs of the device start dark again, as on a strip that was just plugged in.
    public void ResizeZone(string deviceId, int zoneIndex, int ledCount)
    {
        lock (_gate)
        {
            var index = IndexOfLocked(deviceId);
            var device = _devices[index];
            var resized = device.WithZoneLength(zoneIndex, ledCount);

            // Only the one zone changed, so the same total means the same length.
            if (resized.LedCount == device.LedCount)
            {
                return;
            }

            RgbDevice[] devices = [.. _devices];
            devices[index] = resized;
            _devices = devices;
            _leds[deviceId] = new RgbColor[resized.LedCount];
        }

        DevicesChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task<RescanOutcome> RequestRescanAsync(CancellationToken ct)
    {
        DevicesChanged?.Invoke(this, EventArgs.Empty);
        return Task.FromResult(RescanOutcome.Rescanned);
    }

    private static RgbDevice Simulated(string id, string name, DeviceType type, IReadOnlyList<RgbZone> zones) =>
        new(id, name, type, zones) { Source = DeviceSource.Simulated };

    // A zone with its Dutch name for the user, and as its id the English name it had before
    // (RgbZone.Id), which settings.json keeps its length under: so a length saved then still fits,
    // and the name can change, or be translated, without losing it.
    private static RgbZone Fixed(string id, string name, int ledCount) => RgbZone.Fixed(name, ledCount) with { Id = id };

    private static RgbZone Resizable(string id, string name, int ledCount, int minLedCount, int maxLedCount) =>
        new(name, ledCount, minLedCount, maxLedCount) { Id = id };

    // One row of text per row of keys: '#' is a key, anything else a gap. The keys get their LED
    // in reading order, as on many keyboards in OpenRGB.
    private static LedMatrix KeyMap(params string[] rows)
    {
        var width = rows[0].Length;
        var cells = new List<int>(rows.Length * width);
        var led = 0;
        foreach (var row in rows)
        {
            if (row.Length != width)
            {
                throw new ArgumentException("Every row of a key map needs the same width.", nameof(rows));
            }

            foreach (var cell in row)
            {
                cells.Add(cell == '#' ? led++ : LedMatrix.NoLed);
            }
        }

        return new(rows.Length, width, cells);
    }

    private int IndexOfLocked(string deviceId)
    {
        for (var index = 0; index < _devices.Count; index++)
        {
            if (_devices[index].Id == deviceId)
            {
                return index;
            }
        }

        throw DeviceErrors.Unknown(deviceId);
    }

    private RgbColor[] GetBufferLocked(string deviceId) =>
        _leds.TryGetValue(deviceId, out var buffer) ? buffer : throw DeviceErrors.Unknown(deviceId);
}
