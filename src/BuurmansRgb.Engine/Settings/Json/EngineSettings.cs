using System.Text.Json;
using System.Text.Json.Serialization;
using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.Engine.Lighting;
using BuurmansRgb.Providers.Wled;

namespace BuurmansRgb.Engine.Settings;

// The lighting plus the options of the engine besides it.
internal sealed record EngineSettings : LightingStateSettings
{
    // When the simulated devices show; in the file as a word (SimulatedDevicesModeJsonConverter).
    public SimulatedDevicesMode SimulatedDevices { get; set; } = SimulatedDevicesMode.Automatic;

    // "hadRealDevices": whether a real device was ever in the list on this pc
    // (SimulatedDevicesSwitch.HadRealDevices); with Automatic the simulated devices then stay away
    // when OpenRGB is gone. A fact the engine records, not a choice, so it is only in the file
    // once it is true: a pc that only ever had the simulated devices keeps its file as it was.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HadRealDevices { get; set; }

    // "startScenesCreated": whether the engine settled the start scenes on this pc
    // (ProfileLibrary.AddStartScenes): it made them, as there was no profiles.json, or there was
    // one already, also with an empty list. Then they never come again, also not when the user
    // deletes them, or profiles.json as a whole. A fact the engine records, so only in the file
    // once it is true, as hadRealDevices.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool StartScenesCreated { get; set; }

    // "autoStartChosen": whether the user set "Starten met Windows" in the tray menu or the
    // settings app (AutoStartSwitch.Chosen); --first-run, which the installer gives after every
    // install, then leaves it as it is. New settings say false, so the file shows it. Null is a
    // file from before this option, or one that did not read; EngineHost then reads the Run key at
    // each start (off counts as chosen, as such a pc had it on after its first install) and the
    // value goes along with the next save.
    public bool? AutoStartChosen { get; set; }

    // Frames per second of animated effects, kept between 1 and LightingController.MaxFramesPerSecond.
    public int FramesPerSecond { get; set; } = LightingController.DefaultFramesPerSecond;

    // Whether the animation pauses while Windows is locked or asleep, the screen is off or the
    // screen saver runs (AutoPause). The name is from before the screen and the screen saver
    // counted, and stays for settings.json.
    public bool PauseOnLockAndSleep { get; set; } = true;

    // What the lights show during that pause (LightingController.PausedLights); in the file as a
    // word (PausedLightsModeJsonConverter). Keep here, as a file without it is one from before the
    // choice (the engine always writes it), whose devices kept the last frame; only a new file
    // starts with Off (CreateNew).
    public PausedLightsMode PausedLights { get; set; } = PausedLightsMode.Keep;

    // "sceneFade": how long the devices take to go over to a scene, or to "Alles aan" or "Alles
    // uit" (LightingController.SceneFade), in seconds. A file from before the option, without it,
    // gets the default as well; a value outside 0 to 2 is kept within it (ReadSceneFade), and one
    // that is no number is left out (LenientJson).
    public double SceneFade { get; set; } = Contracts.SceneFade.Default.TotalSeconds;

    // Whether the scene of the last time that passed comes on after waking up and at the start
    // (ProfileTimer.CatchUp); off, such a time is skipped.
    public bool CatchUpSceneTimes { get; set; }

    // Whether Ctrl+Alt+Shift+A and Ctrl+Alt+Shift+U switch everything on and off (AllOnOffHotkeys).
    public bool Hotkeys { get; set; } = true;

    // "zoneLengths": by device id, the LED count the user gave each resizable zone, by zone name
    // (RgbZone.Key: the id of a zone that has one, such as the English name of a simulated zone).
    // Null instead of empty, so the default settings stay out of the file.
    public Dictionary<string, Dictionary<string, int>?>? ZoneLengths { get; set; }

    // "zonesAlike": the ids of the devices whose zones show one image (LightingController.ZonesAlike).
    // Null instead of empty, so the default settings stay out of the file; an id that is not
    // text reads as null (LenientJson) and is left out.
    public List<string?>? ZonesAlike { get; set; }

    // "activeScene": the name of the scene that is on (ProfileLibrary.ActiveName), so it is still
    // on after a restart; null, and so not in the file, when none is.
    public string? ActiveScene { get; set; }

    // "customColors": the own colors of the toolbox on Kleur (CustomColorList). Null instead of
    // empty, so the default settings stay out of the file; a color that does not read is null
    // (SettingsOptionalColorJsonConverter) and left out, as are a color twice and every color
    // after the first CustomColors.MaxColors (ReadCustomColors).
    public RgbColor?[]? CustomColors { get; set; }

    // "dismissedOtherRgbSoftware": the ids of the other RGB software whose message the user
    // dismissed (OtherRgbSoftwareCheck.Dismissed, such as "signalrgb"), for good: taking an id out
    // by hand shows its message again. Null instead of empty, so the default settings stay out of
    // the file; an id that is not text reads as null (LenientJson) and is left out.
    public List<string?>? DismissedOtherRgbSoftware { get; set; }

    // "wledDevices": the WLEDs the user added on Apparaten (WledDeviceProvider.Entries), in the
    // order they were added. Null instead of empty, so the default settings stay out of the file; a
    // WLED that is not an object reads as null and is left out.
    public List<WledDeviceSettings?>? WledDevices { get; set; }

    public static EngineSettings CreateDefault() => new() { AutoStartChosen = false };

    // The settings of a new installation, for a pc without settings.json: the devices go off while
    // the pc sleeps or is locked. Not for a file that is there but does not read, or reads as null:
    // that pc had settings, and keeps the last frame as before.
    public static EngineSettings CreateNew() => CreateDefault() with { PausedLights = PausedLightsMode.Off };

    public TimeSpan ReadSceneFade() => Contracts.SceneFade.FromSeconds(SceneFade);

    public EngineSettings WithSceneFade(TimeSpan fade) => this with { SceneFade = fade.TotalSeconds };

    public IReadOnlyList<string> ReadDismissedOtherRgbSoftware() =>
        [.. (DismissedOtherRgbSoftware ?? []).Where(id => !string.IsNullOrEmpty(id)).Select(id => id!).Distinct(StringComparer.OrdinalIgnoreCase)];

    public EngineSettings WithDismissedOtherRgbSoftware(IReadOnlyList<string> ids) => this with
    {
        DismissedOtherRgbSoftware = ids.Count > 0 ? [.. ids] : null,
    };

    public IReadOnlyList<WledEntry> ReadWledDevices() =>
        [.. (WledDevices ?? []).Select(wled => wled?.ToEntry()).OfType<WledEntry>()];

    public EngineSettings WithWledDevices(IReadOnlyList<WledEntry> entries) => this with
    {
        WledDevices = entries.Count > 0 ? [.. entries.Select(WledDeviceSettings.From)] : null,
    };

    public IReadOnlyList<RgbColor> ReadCustomColors() =>
        Contracts.CustomColors.Normalize((CustomColors ?? []).OfType<RgbColor>());

    public EngineSettings WithCustomColors(IReadOnlyList<RgbColor> colors) => this with
    {
        CustomColors = colors.Count > 0 ? [.. colors.Select(color => (RgbColor?)color)] : null,
    };

    // The zone lengths as ZoneLengthKeeper takes them; a device without zones (null) is left out.
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> ReadZoneLengths() =>
        (ZoneLengths ?? []).Where(pair => pair.Value is not null)
            .ToDictionary(pair => pair.Key, pair => (IReadOnlyDictionary<string, int>)pair.Value!);

    public EngineSettings WithZoneLengths(IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> lengths) => this with
    {
        ZoneLengths = lengths.Count > 0
            ? lengths.ToDictionary(pair => pair.Key, pair => (Dictionary<string, int>?)new Dictionary<string, int>(pair.Value))
            : null,
    };

    // Without the ids that are null or empty.
    public IReadOnlySet<string> ReadZonesAlike() =>
        new HashSet<string>((ZonesAlike ?? []).Where(id => !string.IsNullOrEmpty(id)).Select(id => id!), StringComparer.Ordinal);

    // In order, so the file only changes when the devices do.
    public EngineSettings WithZonesAlike(IReadOnlySet<string> deviceIds) => this with
    {
        ZonesAlike = deviceIds.Count > 0 ? [.. deviceIds.Order(StringComparer.Ordinal)] : null,
    };

    public static EngineSettings From(LightingState state) => CreateDefault().WithLighting(state);

    // Whether two lightings come out the same in the file. The records hold dictionaries and
    // lists, which compare by reference.
    public static bool SameLighting(LightingState left, LightingState right) =>
        From(left).ToJson().AsSpan().SequenceEqual(From(right).ToJson());

    // A copy with the lighting of state. It starts from this, so every startup option, also one
    // added later, stays as it is.
    public EngineSettings WithLighting(LightingState state)
    {
        var settings = this with { };
        settings.CopyFrom(state);
        return settings;
    }

    // The settings as settings.json holds them.
    public byte[] ToJson() =>
        JsonSerializer.SerializeToUtf8Bytes(this, EngineSettingsJsonContext.Default.EngineSettings);
}
