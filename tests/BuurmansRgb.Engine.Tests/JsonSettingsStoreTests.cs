using System.Security.AccessControl;
using System.Security.Principal;
using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.Engine.Lighting;
using BuurmansRgb.Engine.Settings;
using BuurmansRgb.Providers.Wled;

namespace BuurmansRgb.Engine.Tests;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly TempDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void LoadOrCreate_NoFile_ReturnsDefaultsAndWritesThem()
    {
        var path = _directory.File("nested/settings.json");
        var store = new JsonSettingsStore(path);

        var settings = store.LoadOrCreate();

        Assert.Equal(EngineSettings.CreateNew(), settings);
        Assert.True(File.Exists(path));
    }

    // A new installation turns the devices off while the pc sleeps or is locked, and writes it, so
    // the next start reads it as an existing file with that choice.
    [Fact]
    public void LoadOrCreate_NoFile_TurnsTheDevicesOffDuringThePauseAndWritesIt()
    {
        var path = _directory.File("settings.json");

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(PausedLightsMode.Off, settings.PausedLights);
        Assert.Contains("\"pausedLights\": \"off\"", File.ReadAllText(path));
        Assert.Equal(PausedLightsMode.Off, new JsonSettingsStore(path).LoadOrCreate().PausedLights);
    }

    // Only the new file differs from the defaults of a file: the rest is the same.
    [Fact]
    public void CreateNew_IsTheDefaultsWithTheDevicesOffDuringThePause() =>
        Assert.Equal(EngineSettings.CreateDefault() with { PausedLights = PausedLightsMode.Off }, EngineSettings.CreateNew());

    // An existing file keeps its choice, also the last frame of the default before "Uitzetten".
    [Theory]
    [InlineData("keep", PausedLightsMode.Keep)]
    [InlineData("dim", PausedLightsMode.Dim)]
    [InlineData("off", PausedLightsMode.Off)]
    public void LoadOrCreate_ExistingFileWithPausedLights_KeepsItsChoice(string word, PausedLightsMode expected)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, $$"""{ "color": "#00FF00", "pausedLights": "{{word}}" }""");

        Assert.Equal(expected, new JsonSettingsStore(path).LoadOrCreate().PausedLights);
    }

    // The engine always writes pausedLights, so a file without it is from before the choice (or
    // written by hand): those devices kept the last frame, and still do. Not "Uitzetten" of a new
    // installation.
    [Fact]
    public void LoadOrCreate_ExistingFileWithoutPausedLights_KeepsTheLastFrame()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "color": "#00FF00", "framesPerSecond": 15 }""");

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(PausedLightsMode.Keep, settings.PausedLights);
        Assert.Equal(15, settings.FramesPerSecond);
    }

    // A file that is there but does not read, or is null: that pc had settings, so not the new
    // default. Also at the next start, when the engine stopped before anything changed: the file
    // that did not read went aside, and the defaults in its place must not look like a new one.
    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    public void LoadOrCreate_ExistingFileThatDoesNotRead_KeepsTheLastFrame(string json)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, json);

        Assert.Equal(PausedLightsMode.Keep, new JsonSettingsStore(path).LoadOrCreate().PausedLights);
        Assert.Equal(PausedLightsMode.Keep, new JsonSettingsStore(path).LoadOrCreate().PausedLights);
    }

    // The defaults written in place of a file that did not read leave autoStartChosen out, so the
    // next start still reads the choice from the Run key; the user's file stays aside.
    [Fact]
    public void LoadOrCreate_FileThatDoesNotRead_WritesTheDefaultsWithoutAnAutostartChoice()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        File.WriteAllText(path, "{ not json");

        store.LoadOrCreate();

        Assert.Equal("{ not json", File.ReadAllText(store.BrokenFilePath));
        Assert.DoesNotContain("autoStartChosen", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Equal(EngineSettings.CreateDefault() with { AutoStartChosen = null }, new JsonSettingsStore(path).LoadOrCreate());
    }

    // Held open without leave to delete, as by an editor: it reads, but cannot go aside. The
    // user's file stays as it is, without defaults written over it.
    [Fact]
    public void LoadOrCreate_FileThatDoesNotReadAndCannotMove_LeavesItAndWritesNothing()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        File.WriteAllText(path, "{ not json");

        EngineSettings settings;
        using (HoldWithoutDelete(path))
        {
            settings = store.LoadOrCreate();
        }

        Assert.Equal(EngineSettings.CreateDefault() with { AutoStartChosen = null }, settings);
        Assert.Equal("{ not json", File.ReadAllText(path));
        Assert.False(File.Exists(store.BrokenFilePath));
    }

    // A later save tries to move it aside again rather than write over it; while that fails it
    // throws, so the saver tries again later.
    [Fact]
    public void Save_FileThatDoesNotReadAndCannotMove_ThrowsAndLeavesIt()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        File.WriteAllText(path, "{ not json");
        var changed = EngineSettings.CreateDefault() with { Color = new RgbColor(0, 255, 0) };

        using (HoldWithoutDelete(path))
        {
            store.LoadOrCreate();

            Assert.ThrowsAny<IOException>(() => store.SaveIfUnchanged(changed));
            Assert.ThrowsAny<IOException>(() => store.Save(changed));
        }

        Assert.Equal("{ not json", File.ReadAllText(path));
        Assert.False(File.Exists(store.BrokenFilePath));
    }

    // Once the file is let go, the next save moves it aside after all and writes its own.
    [Fact]
    public void SaveIfUnchanged_FileThatCouldNotMoveAndIsLetGo_MovesItAsideAndWrites()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        File.WriteAllText(path, "{ not json");
        var changed = EngineSettings.CreateDefault() with { Color = new RgbColor(0, 255, 0) };
        using (HoldWithoutDelete(path))
        {
            store.LoadOrCreate();
            Assert.ThrowsAny<IOException>(() => store.SaveIfUnchanged(changed));
        }

        Assert.True(store.SaveIfUnchanged(changed));

        Assert.Equal("{ not json", File.ReadAllText(store.BrokenFilePath));
        Assert.Equal(new RgbColor(0, 255, 0), new JsonSettingsStore(path).LoadOrCreate().Color);
    }

    [Fact]
    public void Save_ThenLoad_RoundTripsSettings()
    {
        var store = new JsonSettingsStore(_directory.File("settings.json"));
        var saved = new EngineSettings { Color = new RgbColor(255, 136, 0), Brightness = 0.4 };

        store.Save(saved);

        Assert.Equal(saved, store.LoadOrCreate());
    }

    [Fact]
    public void Save_WritesReadableJsonWithHexColor()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(new EngineSettings { Color = new RgbColor(255, 136, 0), Brightness = 0.5 });

        var json = File.ReadAllText(path);
        Assert.Contains("\"color\": \"#FF8800\"", json);
        Assert.Contains("\"brightness\": 0.5", json);
    }

    [Fact]
    public void Save_ThenLoad_RoundTripsEffectAndDevices()
    {
        var store = new JsonSettingsStore(_directory.File("settings.json"));
        var fan = new LightingSettings { Color = new RgbColor(0, 255, 0), Brightness = 0.25 };

        store.Save(new EngineSettings { Devices = new() { ["simulated-fan"] = fan } });

        var loaded = store.LoadOrCreate();
        Assert.Equal(EffectIds.Static, loaded.Effect);
        Assert.Equal(fan, Assert.Single(loaded.Devices!).Value);
    }

    [Fact]
    public void Load_LedColorsAndFrameRateWrittenByHand_AreRead()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "framesPerSecond": 45, "ledColors": { "simulated-fan": ["#FF0000", "#0000FF"] } }""");

        var loaded = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(45, loaded.FramesPerSecond);
        Assert.Equal([new RgbColor(255, 0, 0), new RgbColor(0, 0, 255)], loaded.LedColors!["simulated-fan"]!);
    }

    [Fact]
    public void Load_DeviceSwitchedOffByHand_IsOff()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "devices": { "simulated-fan": { "color": "#00FF00", "on": false } } }""");

        var state = new JsonSettingsStore(path).LoadOrCreate().ToLightingState();

        Assert.True(state.Global.On);
        Assert.False(state.For("simulated-fan").On);
    }

    [Theory]
    [InlineData("""{ "color": "#FF8800" }""", true)]
    [InlineData("""{ "pauseOnLockAndSleep": false }""", false)]
    public void Load_PauseOnLockAndSleep_IsOnUnlessTurnedOff(string json, bool expected)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, json);

        Assert.Equal(expected, new JsonSettingsStore(path).LoadOrCreate().PauseOnLockAndSleep);
    }

    // A settings file from before the option gets the hotkeys.
    [Theory]
    [InlineData("""{ "color": "#FF8800" }""", true)]
    [InlineData("""{ "hotkeys": false }""", false)]
    public void Load_Hotkeys_AreOnUnlessTurnedOff(string json, bool expected)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, json);

        Assert.Equal(expected, new JsonSettingsStore(path).LoadOrCreate().Hotkeys);
    }

    [Fact]
    public void Save_Hotkeys_IsWrittenUnderItsName()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(new EngineSettings { Hotkeys = false });

        Assert.Contains("\"hotkeys\": false", File.ReadAllText(path), StringComparison.Ordinal);
    }

    // A file from before, or without the line: this pc never had a real device.
    [Theory]
    [InlineData("""{ "color": "#FF8800" }""", false)]
    [InlineData("""{ "hadRealDevices": false }""", false)]
    [InlineData("""{ "hadRealDevices": true }""", true)]
    public void Load_HadRealDevices_IsOffUnlessRecorded(string json, bool expected)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, json);

        Assert.Equal(expected, new JsonSettingsStore(path).LoadOrCreate().HadRealDevices);
    }

    // A fact the engine records, not a choice: in the file only once it is true.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Save_HadRealDevices_IsWrittenOnlyOnceTrue(bool hadRealDevices)
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(new EngineSettings { HadRealDevices = hadRealDevices });

        Assert.Equal(hadRealDevices, File.ReadAllText(path).Contains("\"hadRealDevices\": true", StringComparison.Ordinal));
        Assert.DoesNotContain("\"hadRealDevices\": false", File.ReadAllText(path), StringComparison.Ordinal);
    }

    // A file from before the start scenes, or without the line: not settled yet, so EngineHost
    // looks whether there is a profiles.json. A new file has it neither.
    [Theory]
    [InlineData("""{ "color": "#FF8800" }""", false)]
    [InlineData("""{ "startScenesCreated": false }""", false)]
    [InlineData("""{ "startScenesCreated": true }""", true)]
    public void Load_StartScenesCreated_IsOffUnlessRecorded(string json, bool expected)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, json);

        Assert.Equal(expected, new JsonSettingsStore(path).LoadOrCreate().StartScenesCreated);
        Assert.False(new JsonSettingsStore(_directory.File("new.json")).LoadOrCreate().StartScenesCreated);
    }

    // Only a file that is there and does not read: then the engine decides nothing on what it got.
    [Fact]
    public void LoadDidNotRead_OnlyForAFileThatIsThereButDoesNotRead()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);

        store.LoadOrCreate();
        Assert.False(store.LoadDidNotRead);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            store.LoadOrCreate();
        }

        Assert.True(store.LoadDidNotRead);

        store.LoadOrCreate();
        Assert.False(store.LoadDidNotRead);

        File.WriteAllText(path, "{ not json");
        store.LoadOrCreate();
        Assert.True(store.LoadDidNotRead);
    }

    // Also a fact the engine records: in the file only once it is true.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Save_StartScenesCreated_IsWrittenOnlyOnceTrue(bool created)
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(new EngineSettings { StartScenesCreated = created });

        Assert.Equal(created, File.ReadAllText(path).Contains("\"startScenesCreated\": true", StringComparison.Ordinal));
        Assert.DoesNotContain("\"startScenesCreated\": false", File.ReadAllText(path), StringComparison.Ordinal);
    }

    // A file from before the option reads as null, so EngineHost asks the Run key; a new file says
    // false, as nobody chose yet.
    [Theory]
    [InlineData("""{ "color": "#FF8800" }""", null)]
    [InlineData("""{ "autoStartChosen": false }""", false)]
    [InlineData("""{ "autoStartChosen": true }""", true)]
    [InlineData("""{ "autoStartChosen": "ja" }""", null)]
    public void Load_AutoStartChosen_IsNullForAFileFromBefore(string json, bool? expected)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, json);

        Assert.Equal(expected, new JsonSettingsStore(path).LoadOrCreate().AutoStartChosen);
    }

    [Fact]
    public void LoadOrCreate_NoFile_WritesAutoStartChosenFalse()
    {
        var path = _directory.File("settings.json");

        Assert.False(new JsonSettingsStore(path).LoadOrCreate().AutoStartChosen);
        Assert.Contains("\"autoStartChosen\": false", File.ReadAllText(path), StringComparison.Ordinal);
    }

    // A file that is there but does not read may hold a choice, which --first-run must not overrule.
    [Fact]
    public void LoadOrCreate_BrokenFile_DoesNotKnowTheChoice()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, "{ not json");

        Assert.Null(new JsonSettingsStore(path).LoadOrCreate().AutoStartChosen);
    }

    [Fact]
    public void Save_CustomColors_AreWrittenUnderTheirNameAndReadBack()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);

        store.Save(EngineSettings.CreateDefault().WithCustomColors([new RgbColor(255, 0, 0), new RgbColor(0, 136, 255)]));

        Assert.Contains("\"customColors\": [", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Contains("\"#0088FF\"", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Equal([new RgbColor(255, 0, 0), new RgbColor(0, 136, 255)], new JsonSettingsStore(path).LoadOrCreate().ReadCustomColors());
    }

    // No own colors, as in a settings file from before them, stay out of the file.
    [Fact]
    public void Save_NoCustomColors_LeavesThemOut()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(EngineSettings.CreateDefault().WithCustomColors([]));

        Assert.DoesNotContain("customColors", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Empty(new JsonSettingsStore(path).LoadOrCreate().ReadCustomColors());
    }

    // A color that does not read and a color twice are left out; the rest and the rest of the
    // file count. A list that is no list is left out as a whole.
    [Theory]
    [InlineData("""{ "color": "#FF8800", "customColors": ["#FF0000", "purple", 42, "#ff0000", "#0000FF"] }""", "#FF0000 #0000FF")]
    [InlineData("""{ "color": "#FF8800", "customColors": "rood" }""", "")]
    [InlineData("""{ "color": "#FF8800", "customColors": null }""", "")]
    public void Load_CustomColors_LeavesOutWhatDoesNotRead(string json, string expected)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, json);

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(expected, string.Join(" ", settings.ReadCustomColors().Select(color => color.ToHex())));
        Assert.Equal(new RgbColor(255, 136, 0), settings.Color);
    }

    // More than the most, as an edit by hand may give: the first twelve count, so no own color the
    // user had goes.
    [Fact]
    public void Load_MoreThanTwelveCustomColors_KeepsTheFirstTwelve()
    {
        var path = _directory.File("settings.json");
        var colors = Enumerable.Range(1, 14).Select(i => new RgbColor((byte)i, 0, 0)).ToList();
        File.WriteAllText(path, $$"""{ "customColors": [{{string.Join(", ", colors.Select(color => $"\"{color.ToHex()}\""))}}] }""");

        var read = new JsonSettingsStore(path).LoadOrCreate().ReadCustomColors();

        Assert.Equal(colors.Take(CustomColors.MaxColors), read);
    }

    // A settings file from before the option skips the times as before.
    [Theory]
    [InlineData("""{ "color": "#FF8800" }""", false)]
    [InlineData("""{ "catchUpSceneTimes": true }""", true)]
    public void Load_CatchUpSceneTimes_IsOffUnlessTurnedOn(string json, bool expected)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, json);

        Assert.Equal(expected, new JsonSettingsStore(path).LoadOrCreate().CatchUpSceneTimes);
    }

    [Fact]
    public void Save_CatchUpSceneTimes_IsWrittenUnderItsName()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(new EngineSettings { CatchUpSceneTimes = true });

        Assert.Contains("\"catchUpSceneTimes\": true", File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void Save_LedWithoutAColorOfItsOwn_RoundTripsAsNull()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);

        store.Save(new EngineSettings { LedColors = new() { ["simulated-fan"] = [null, new RgbColor(255, 0, 0)] } });

        Assert.Contains("null", File.ReadAllText(path));
        Assert.Equal([null, new RgbColor(255, 0, 0)], store.LoadOrCreate().LedColors!["simulated-fan"]!);
    }

    [Fact]
    public void Save_EffectColors_AreWrittenByEffectAndRoundTrip()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        var colors = EffectColors.None.With(EffectIds.Fire, [new RgbColor(0, 0, 64), new RgbColor(0, 0, 255)]);

        store.Save(EngineSettings.From(LightingStates.Uniform(DeviceLighting.Default with { EffectColors = colors })));

        var json = File.ReadAllText(path);
        Assert.Contains("\"effectColors\": {", json, StringComparison.Ordinal);
        Assert.Contains("\"fire\": [", json, StringComparison.Ordinal);
        Assert.Contains("\"#000040\"", json, StringComparison.Ordinal);
        Assert.Equal(colors, store.LoadOrCreate().ToDeviceLighting().EffectColors);
    }

    [Fact]
    public void Save_Defaults_LeavesEffectColorsOutOfTheFile()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(EngineSettings.CreateDefault());

        Assert.DoesNotContain("effectColors", File.ReadAllText(path), StringComparison.Ordinal);
    }

    // Back to the default colors ("Standaardkleuren"): the list goes out of the file again, for the
    // whole house and for a device of its own.
    [Fact]
    public void Save_AfterTheListsAreRemoved_LeavesEffectColorsOutOfTheFile()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        var colors = EffectColors.None.With(EffectIds.Comet, [new RgbColor(0, 0, 64)]);
        var state = LightingStates.WithDevices(DeviceLighting.Default with { EffectColors = colors }, new Dictionary<string, DeviceLighting>
        {
            ["simulated-fan"] = DeviceLighting.Default with { EffectId = EffectIds.Fire, EffectColors = colors.With(EffectIds.Fire, [new RgbColor(0, 0, 255)]) },
        });
        store.Save(EngineSettings.From(state));
        Assert.Contains("effectColors", File.ReadAllText(path), StringComparison.Ordinal);
        var cleared = LightingStates.WithDevices(DeviceLighting.Default with { EffectColors = colors.Without(EffectIds.Comet) }, new Dictionary<string, DeviceLighting>
        {
            ["simulated-fan"] = state.For("simulated-fan") with { EffectColors = state.For("simulated-fan").EffectColors.Without(EffectIds.Comet).Without(EffectIds.Fire) },
        });

        store.Save(EngineSettings.From(cleared));

        Assert.DoesNotContain("effectColors", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Equal(EffectColors.None, store.LoadOrCreate().ToLightingState().For("simulated-fan").EffectColors);
    }

    // A file from before the lists: every effect has its default colors.
    [Fact]
    public void LoadOrCreate_WithoutEffectColors_GivesEveryEffectItsDefault()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "color": "#FF8800", "effect": "fire", "devices": { "simulated-fan": { "effect": "comet" } } }""");

        var state = new JsonSettingsStore(path).LoadOrCreate().ToLightingState();

        Assert.Equal(EffectColors.None, state.Global.EffectColors);
        Assert.Equal(EffectColors.None, state.For("simulated-fan").EffectColors);
    }

    [Fact]
    public void Save_Direction_IsWrittenInDegreesAndRoundTrips()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        var state = LightingStates.WithDevices(DeviceLighting.Default with { EffectId = EffectIds.Rainbow, Direction = 0 }, new Dictionary<string, DeviceLighting>
        {
            ["simulated-keyboard"] = DeviceLighting.Default with { EffectId = EffectIds.Rainbow, Direction = 45 },
        });

        store.Save(EngineSettings.From(state));

        var json = File.ReadAllText(path);
        Assert.Contains("\"direction\": 0", json, StringComparison.Ordinal);
        Assert.Contains("\"direction\": 45", json, StringComparison.Ordinal);
        var loaded = store.LoadOrCreate().ToLightingState();
        Assert.Equal(0, loaded.Global.Direction);
        Assert.Equal(45, loaded.For("simulated-keyboard").Direction);
    }

    // Along the LEDs, the default, stays out of the file, so an older version reads it as before.
    [Fact]
    public void Save_WithoutDirection_LeavesItOutOfTheFile()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(EngineSettings.From(LightingStates.Uniform(DeviceLighting.Default with { EffectId = EffectIds.Rainbow })));

        Assert.DoesNotContain("direction", File.ReadAllText(path), StringComparison.Ordinal);
    }

    // A file from before the direction: every effect runs along the LEDs.
    [Fact]
    public void LoadOrCreate_WithoutDirection_RunsAlongTheLeds()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "effect": "rainbow", "devices": { "simulated-fan": { "effect": "wave" } } }""");

        var state = new JsonSettingsStore(path).LoadOrCreate().ToLightingState();

        Assert.Null(state.Global.Direction);
        Assert.Null(state.For("simulated-fan").Direction);
    }

    // Written by hand: outside one turn it is the same way within it, a fraction is rounded, and a
    // word is left out while the rest of the lighting stays.
    [Theory]
    [InlineData("-90", 270)]
    [InlineData("450", 90)]
    [InlineData("45.4", 45)]
    [InlineData("359.7", 0)]
    [InlineData("\"diagonaal\"", null)]
    [InlineData("null", null)]
    public void LoadOrCreate_DirectionWrittenByHand_IsReadWithinOneTurn(string written, int? degrees)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, $$"""{ "effect": "rainbow", "brightness": 0.5, "direction": {{written}} }""");

        var lighting = new JsonSettingsStore(path).LoadOrCreate().ToDeviceLighting();

        Assert.Equal(degrees, lighting.Direction);
        Assert.Equal(EffectIds.Rainbow, lighting.EffectId);
        Assert.Equal(0.5, lighting.Brightness);
    }

    [Fact]
    public void Save_ScreenLayout_RoundTrips()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        var layout = new ScreenLayout
        {
            MonitorId = @"\\?\DISPLAY#ABC#1",
            MonitorName = "Links",
            Leds = new ScreenLedCounts(40, 24, 36, 24),
            StartCorner = ScreenCorner.TopRight,
            IsClockwise = false,
            BottomGap = 4,
            Depth = 20,
            Smoothing = 300,
            ColorStrength = 40,
        };
        var lighting = DeviceLighting.Default with { EffectId = EffectIds.Screen, Screen = layout };

        store.Save(EngineSettings.From(LightingStates.WithDevices(DeviceLighting.Default, new Dictionary<string, DeviceLighting> { ["wled"] = lighting })));

        Assert.Contains("\"startCorner\": \"topright\"", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Equal(layout, store.LoadOrCreate().ToLightingState().For("wled").Screen);
    }

    [Fact]
    public void Save_WithoutScreenLayout_LeavesItOutOfTheFile()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(EngineSettings.CreateDefault());

        Assert.DoesNotContain("screen", File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "depth": 0, "smoothing": -5, "bottomGap": -1, "colorStrength": -1 }""", ScreenLayout.MinDepth, 0, 0, 0)]
    [InlineData("""{ "depth": 900, "smoothing": 99999, "bottomGap": 99999, "colorStrength": 900 }""", ScreenLayout.MaxDepth, ScreenLayout.MaxSmoothing, ScreenLedCounts.MaximumPerSide, ScreenLayout.MaxColorStrength)]
    [InlineData("""{ "depth": "diep", "smoothing": null, "bottomGap": [], "startCorner": "midden", "monitor": 3, "colorStrength": "veel" }""", ScreenLayout.DefaultDepth, ScreenLayout.DefaultSmoothing, 0, ScreenLayout.DefaultColorStrength)]
    [InlineData("{}", ScreenLayout.DefaultDepth, ScreenLayout.DefaultSmoothing, 0, ScreenLayout.DefaultColorStrength)]
    public void LoadOrCreate_ScreenLayoutWrittenByHand_IsKeptWithinItsRange(string written, int depth, int smoothing, int bottomGap, int colorStrength)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, $$"""{ "devices": { "wled": { "effect": "screen", "brightness": 0.5, "screen": {{written}} } } }""");

        var lighting = new JsonSettingsStore(path).LoadOrCreate().ToLightingState().For("wled");

        Assert.Equal(new ScreenLayout { Depth = depth, Smoothing = smoothing, BottomGap = bottomGap, ColorStrength = colorStrength }, lighting.Screen);
        Assert.Equal(EffectIds.Screen, lighting.EffectId);
        Assert.Equal(0.5, lighting.Brightness);
    }

    [Fact]
    public void LoadOrCreate_WhenOnlyOneSideHasLeds_GivesTheOthersNone()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "effect": "screen", "screen": { "top": 5000 } }""");

        var lighting = new JsonSettingsStore(path).LoadOrCreate().ToDeviceLighting();

        Assert.Equal(new ScreenLedCounts(ScreenLedCounts.MaximumPerSide, 0, 0, 0), lighting.Screen?.Leds);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"links\"")]
    [InlineData("[1, 2]")]
    public void LoadOrCreate_WhenTheScreenLayoutIsNoObject_UsesTheDefaultLayout(string written)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, $$"""{ "effect": "screen", "screen": {{written}} }""");

        var lighting = new JsonSettingsStore(path).LoadOrCreate().ToDeviceLighting();

        Assert.Null(lighting.Screen);
        Assert.Equal(EffectIds.Screen, lighting.EffectId);
    }

    [Fact]
    public void Load_ZoneLengthsWrittenByHand_AreReadByDeviceAndZoneName()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "zoneLengths": { "simulated-argb": { "ARGB 2": 15 }, "gone": null } }""");

        var lengths = new JsonSettingsStore(path).LoadOrCreate().ReadZoneLengths();

        var device = Assert.Single(lengths);
        Assert.Equal("simulated-argb", device.Key);
        Assert.Equal(15, device.Value["ARGB 2"]);
    }

    [Fact]
    public void Save_ZoneLengths_RoundTrip()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        var lengths = new Dictionary<string, IReadOnlyDictionary<string, int>> { ["simulated-argb"] = new Dictionary<string, int> { ["ARGB 2"] = 15 } };

        store.Save(EngineSettings.CreateDefault().WithZoneLengths(lengths));

        Assert.Contains("\"zoneLengths\"", File.ReadAllText(path));
        Assert.Equal(lengths, store.LoadOrCreate().ReadZoneLengths());
    }

    [Fact]
    public void Save_Defaults_LeavesZoneLengthsOutOfTheFile()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(EngineSettings.CreateDefault().WithZoneLengths(new Dictionary<string, IReadOnlyDictionary<string, int>>()));

        Assert.DoesNotContain("zoneLengths", File.ReadAllText(path));
    }

    [Fact]
    public void Save_LedColorZoneLengths_RoundTrip()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);

        store.Save(new EngineSettings { LedColors = new() { ["simulated-argb"] = [Red] }, LedColorZoneLengths = new() { ["simulated-argb"] = [30, 10] } });

        Assert.Contains("\"ledColorZoneLengths\"", File.ReadAllText(path));
        Assert.Equal([30, 10], store.LoadOrCreate().ToLightingState().LedColors["simulated-argb"].ZoneLengths!);
    }

    [Fact]
    public void Save_ZonesAlike_RoundTripInOrder()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);

        store.Save(EngineSettings.CreateDefault().WithZonesAlike(new HashSet<string> { "simulated-mouse", "simulated-headset" }));

        Assert.Contains("\"zonesAlike\"", File.ReadAllText(path));
        Assert.Equal(["simulated-headset", "simulated-mouse"], store.LoadOrCreate().ZonesAlike!);
        Assert.Equal(new HashSet<string> { "simulated-headset", "simulated-mouse" }, store.LoadOrCreate().ReadZonesAlike());
    }

    [Fact]
    public void Save_Defaults_LeavesZonesAlikeOutOfTheFile()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(EngineSettings.CreateDefault().WithZonesAlike(new HashSet<string>()));

        Assert.DoesNotContain("zonesAlike", File.ReadAllText(path));
    }

    // Only that id is left out, or the list when it is no list; the rest of the file counts.
    [Theory]
    [InlineData("""["simulated-mouse", 5, null, "", { "id": "simulated-gpu" }]""", "simulated-mouse")]
    [InlineData("\"simulated-mouse\"", null)]
    [InlineData("true", null)]
    public void Load_ZonesAlikeWrittenByHand_LeavesOutWhatIsNoId(string zonesAlike, string? expected)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, $$"""{ "color": "#FF0000", "zonesAlike": {{zonesAlike}} }""");
        using var trace = new TraceCapture();

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(Red, settings.Color);
        Assert.Equal(expected is null ? [] : [expected], settings.ReadZonesAlike());
    }

    [Fact]
    public void Save_DismissedOtherRgbSoftware_RoundTrips()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);

        store.Save(EngineSettings.CreateDefault().WithDismissedOtherRgbSoftware(["signalrgb", "openrgb"]));

        Assert.Contains("\"dismissedOtherRgbSoftware\"", File.ReadAllText(path));
        Assert.Equal(["signalrgb", "openrgb"], store.LoadOrCreate().ReadDismissedOtherRgbSoftware());
    }

    [Fact]
    public void Save_Defaults_LeavesDismissedOtherRgbSoftwareOutOfTheFile()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(EngineSettings.CreateDefault().WithDismissedOtherRgbSoftware([]));

        Assert.DoesNotContain("dismissedOtherRgbSoftware", File.ReadAllText(path));
    }

    // Only what is no id is left out, or the list when it is no list; the rest of the file counts.
    [Theory]
    [InlineData("""["signalrgb", 5, null, "", "signalrgb", "icue"]""", "signalrgb icue")]
    [InlineData("""["SignalRGB", "signalrgb"]""", "SignalRGB")]
    [InlineData("\"signalrgb\"", "")]
    public void Load_DismissedOtherRgbSoftwareWrittenByHand_LeavesOutWhatIsNoId(string dismissed, string expected)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, $$"""{ "color": "#FF0000", "dismissedOtherRgbSoftware": {{dismissed}} }""");
        using var trace = new TraceCapture();

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(Red, settings.Color);
        Assert.Equal(expected, string.Join(" ", settings.ReadDismissedOtherRgbSoftware()));
    }

    [Fact]
    public void Save_WledDevices_RoundTrips()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        WledEntry[] wleds = [new("192.168.1.40", "wled:a842e3010203", "WLED-Bureau", 120), new("wled-kast.local", null, null, 0)];

        store.Save(EngineSettings.CreateDefault().WithWledDevices(wleds));

        Assert.Contains("\"wledDevices\"", File.ReadAllText(path));
        Assert.Equal(wleds, store.LoadOrCreate().ReadWledDevices());
    }

    [Fact]
    public void Save_Defaults_LeavesWledDevicesOutOfTheFile()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(EngineSettings.CreateDefault().WithWledDevices([]));

        Assert.DoesNotContain("wledDevices", File.ReadAllText(path));
    }

    // A value of the wrong type is left out, and a WLED without a host; the rest of the file counts.
    [Fact]
    public void Load_WledDevicesWrittenByHand_LeavesOutWhatHasNoHost()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "color": "#FF0000", "wledDevices": [{ "host": "192.168.1.40", "ledCount": "many" }, { "name": "Kast" }, 5, null, { "host": 7 }] }""");
        using var trace = new TraceCapture();

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(Red, settings.Color);
        Assert.Equal([new WledEntry("192.168.1.40", null, null, 0)], settings.ReadWledDevices());
    }

    // Counts that add up past what an int can hold would make the colors land at a negative index.
    [Theory]
    [InlineData("[2000000000, 2000000000, 5]")]
    [InlineData("[100000, 1]")]
    public void Load_ZoneLengthsOfFarMoreLedsThanADeviceHas_AreLeftOut(string lengths)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, $$"""{ "ledColors": { "a": ["#FF0000"] }, "ledColorZoneLengths": { "a": {{lengths}} } }""");

        var state = new JsonSettingsStore(path).LoadOrCreate().ToLightingState();

        Assert.Equal([Red], state.LedColors["a"].Colors);
        Assert.Null(state.LedColors["a"].ZoneLengths);
    }

    // A file from before the zone lengths were stored, or with a count that cannot be right.
    [Fact]
    public void Load_LedColorsWithoutOrWithWrongZoneLengths_HaveNone()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "ledColors": { "a": ["#FF0000"], "b": ["#FF0000"] }, "ledColorZoneLengths": { "b": [3, -1] } }""");

        var state = new JsonSettingsStore(path).LoadOrCreate().ToLightingState();

        Assert.Equal(2, state.LedColors.Count);
        Assert.All(state.LedColors.Values, entry => Assert.Null(entry.ZoneLengths));
    }

    // One odd value leaves out only itself; the rest of the file, lighting included, still counts.
    [Fact]
    public void Load_ZoneLengthsThatAreNotNumbers_LeavesOutOnlyThose()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """
            {
              "color": "#FF8800",
              "framesPerSecond": 12,
              "zoneLengths": { "a": { "One": "30", "Two": 12, "Three": 2.5, "Four": null }, "b": 5, "c": { "Five": 7 } },
              "ledColorZoneLengths": { "a": [1, "x"], "b": 4, "c": [3, 4] }
            }
            """);

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(Orange, settings.Color);
        Assert.Equal(12, settings.FramesPerSecond);
        var lengths = settings.ReadZoneLengths();
        Assert.Equal(["a", "c"], lengths.Keys.Order());
        Assert.Equal(new Dictionary<string, int> { ["Two"] = 12 }, lengths["a"]);
        Assert.Equal(new Dictionary<string, int> { ["Five"] = 7 }, lengths["c"]);
        Assert.Equal(["c"], settings.LedColorZoneLengths!.Keys);
        Assert.Equal([3, 4], settings.LedColorZoneLengths["c"]!);
    }

    [Theory]
    [InlineData("""{ "color": "#FF8800", "zoneLengths": [1, 2] }""")]
    [InlineData("""{ "color": "#FF8800", "ledColorZoneLengths": "none" }""")]
    public void Load_ZoneLengthsOfAnotherShape_LeavesOutOnlyThose(string content)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, content);

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(Orange, settings.Color);
        Assert.Empty(settings.ReadZoneLengths());
        Assert.Empty(settings.ToLightingState().LedColors);
    }

    [Fact]
    public void Save_Defaults_LeavesLedColorsOutOfTheFile()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(EngineSettings.CreateDefault());

        Assert.DoesNotContain("ledColors", File.ReadAllText(path));
    }

    [Fact]
    public void Save_Defaults_LeavesDevicesOutOfTheFile()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).Save(EngineSettings.CreateDefault());

        Assert.DoesNotContain("devices", File.ReadAllText(path));
    }

    [Fact]
    public void LoadOrCreate_HandWrittenDevices_ReadsThem()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "color": "#FF0000", "devices": { "simulated-fan": { "color": "#0000FF" } } }""");

        var state = new JsonSettingsStore(path).LoadOrCreate().ToLightingState();

        Assert.Equal(new RgbColor(255, 0, 0), state.Global.Color);
        Assert.Equal(new RgbColor(0, 0, 255), state.For("simulated-fan").Color);
        Assert.Equal(1.0, state.For("simulated-fan").Brightness);
    }

    [Fact]
    public void LoadOrCreate_HandWrittenFile_ReadsColorAndBrightness()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "color": "#00ff00", "brightness": 0.25 }""");

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(new EngineSettings { Color = new RgbColor(0, 255, 0), Brightness = 0.25 }, settings);
    }

    [Fact]
    public void LoadOrCreate_MissingProperties_UsesDefaultsForThem()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "color": "#0000FF" }""");

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(EngineSettings.CreateDefault().Brightness, settings.Brightness);
        Assert.Equal(new RgbColor(0, 0, 255), settings.Color);
        Assert.Equal(SimulatedDevicesMode.Automatic, settings.SimulatedDevices);
    }

    // True is what older versions wrote by themselves, so it is no choice of the user.
    [Theory]
    [InlineData("true", SimulatedDevicesMode.Automatic)]
    [InlineData("false", SimulatedDevicesMode.Never)]
    [InlineData("\"automatic\"", SimulatedDevicesMode.Automatic)]
    [InlineData("\"always\"", SimulatedDevicesMode.Always)]
    [InlineData("\"never\"", SimulatedDevicesMode.Never)]
    [InlineData("\"Never\"", SimulatedDevicesMode.Never)]
    [InlineData("\"only-on-tuesdays\"", SimulatedDevicesMode.Automatic)]
    [InlineData("\"1\"", SimulatedDevicesMode.Automatic)]
    public void LoadOrCreate_SimulatedDevices_ReadsTheMode(string value, SimulatedDevicesMode expected)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, $$"""{ "color": "#00FF00", "simulatedDevices": {{value}} }""");

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(expected, settings.SimulatedDevices);
        Assert.Equal(new RgbColor(0, 255, 0), settings.Color);
    }

    // Anything else must not cost the rest of the file, or the next save would overwrite the lighting.
    [Theory]
    [InlineData("2")]
    [InlineData("null")]
    [InlineData("""{ "mode": "never" }""")]
    [InlineData("""["never", 1]""")]
    public void LoadOrCreate_SimulatedDevicesNoWord_ReadsAutomaticAndKeepsTheRest(string value)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, $$"""{ "color": "#00FF00", "simulatedDevices": {{value}}, "brightness": 0.25 }""");

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(SimulatedDevicesMode.Automatic, settings.SimulatedDevices);
        Assert.Equal(new RgbColor(0, 255, 0), settings.Color);
        Assert.Equal(0.25, settings.Brightness);
    }

    [Theory]
    [InlineData(SimulatedDevicesMode.Automatic, "automatic")]
    [InlineData(SimulatedDevicesMode.Always, "always")]
    [InlineData(SimulatedDevicesMode.Never, "never")]
    public void Save_SimulatedDevices_WritesTheModeAsAWordAndReadsItBack(SimulatedDevicesMode mode, string word)
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);

        store.Save(new EngineSettings { SimulatedDevices = mode });

        Assert.Contains($"\"simulatedDevices\": \"{word}\"", File.ReadAllText(path));
        Assert.Equal(mode, store.LoadOrCreate().SimulatedDevices);
    }

    // A file from before the choice keeps the last frame; so does anything that is not one of the words.
    [Theory]
    [InlineData("""{ "color": "#00FF00" }""", PausedLightsMode.Keep)]
    [InlineData("""{ "color": "#00FF00", "pausedLights": "keep" }""", PausedLightsMode.Keep)]
    [InlineData("""{ "color": "#00FF00", "pausedLights": "dim" }""", PausedLightsMode.Dim)]
    [InlineData("""{ "color": "#00FF00", "pausedLights": "Off" }""", PausedLightsMode.Off)]
    [InlineData("""{ "color": "#00FF00", "pausedLights": "dark" }""", PausedLightsMode.Keep)]
    [InlineData("""{ "color": "#00FF00", "pausedLights": "2" }""", PausedLightsMode.Keep)]
    [InlineData("""{ "color": "#00FF00", "pausedLights": 2 }""", PausedLightsMode.Keep)]
    [InlineData("""{ "color": "#00FF00", "pausedLights": false }""", PausedLightsMode.Keep)]
    [InlineData("""{ "color": "#00FF00", "pausedLights": null }""", PausedLightsMode.Keep)]
    [InlineData("""{ "color": "#00FF00", "pausedLights": { "mode": "off" } }""", PausedLightsMode.Keep)]
    public void LoadOrCreate_PausedLights_ReadsTheModeAndKeepsTheRest(string json, PausedLightsMode expected)
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, json);

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(expected, settings.PausedLights);
        Assert.Equal(new RgbColor(0, 255, 0), settings.Color);
    }

    [Theory]
    [InlineData(PausedLightsMode.Keep, "keep")]
    [InlineData(PausedLightsMode.Dim, "dim")]
    [InlineData(PausedLightsMode.Off, "off")]
    public void Save_PausedLights_WritesTheModeAsAWordAndReadsItBack(PausedLightsMode mode, string word)
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);

        store.Save(new EngineSettings { PausedLights = mode });

        Assert.Contains($"\"pausedLights\": \"{word}\"", File.ReadAllText(path));
        Assert.Equal(mode, store.LoadOrCreate().PausedLights);
    }

    [Fact]
    public void LoadOrCreate_NoFile_WritesTheSimulatedDevicesOption()
    {
        var path = _directory.File("settings.json");

        new JsonSettingsStore(path).LoadOrCreate();

        Assert.Contains("\"simulatedDevices\": \"automatic\"", File.ReadAllText(path));
    }

    // Set aside, so saving the defaults later does not overwrite what the user had.
    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "brightness": 0.4, }""")]
    [InlineData("""[{ "brightness": 0.4 }]""")]
    [InlineData("42")]
    [InlineData("""{ "brightness": 0.4, "brightness": "hoog" }""")]
    public void LoadOrCreate_InvalidFile_ReturnsDefaultsAndMovesTheFileAside(string content)
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        File.WriteAllText(path, content);

        var settings = store.LoadOrCreate();
        store.Save(settings);

        Assert.Equal(EngineSettings.CreateDefault() with { AutoStartChosen = null }, settings);
        Assert.Equal(content, File.ReadAllText(store.BrokenFilePath));
    }

    // One value of the wrong type must not cost the rest of the lighting in the file either.
    [Fact]
    public void LoadOrCreate_ValuesOfTheWrongType_TakeTheirDefaultAndKeepTheRest()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        File.WriteAllText(path, """
            {
              "color": "#FF8800",
              "brightness": "hoog",
              "on": "ja",
              "effect": 5,
              "speed": true,
              "framesPerSecond": "snel",
              "pauseOnLockAndSleep": "nee",
              "devices": {
                "simulated-fan": { "color": "#00FF00", "brightness": { "value": 1 } },
                "simulated.strip [1]": { "color": "#0000FF", "on": 0 }
              }
            }
            """);
        using var trace = new TraceCapture();

        var settings = store.LoadOrCreate();

        var defaults = EngineSettings.CreateDefault();
        Assert.Equal(new RgbColor(255, 136, 0), settings.Color);
        Assert.Equal(defaults.Brightness, settings.Brightness);
        Assert.Equal(defaults.On, settings.On);
        Assert.Equal(defaults.Effect, settings.Effect);
        Assert.Equal(defaults.Speed, settings.Speed);
        Assert.Equal(defaults.FramesPerSecond, settings.FramesPerSecond);
        Assert.Equal(defaults.PauseOnLockAndSleep, settings.PauseOnLockAndSleep);
        Assert.Equal(new LightingSettings { Color = new RgbColor(0, 255, 0) }, settings.Devices!["simulated-fan"]);
        Assert.Equal(new LightingSettings { Color = new RgbColor(0, 0, 255) }, settings.Devices!["simulated.strip [1]"]);
        Assert.False(File.Exists(store.BrokenFilePath));
        Assert.Contains(trace.Messages, message => message.Contains("$.brightness", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""{ "color": "#FF8800", "devices": 5 }""")]
    [InlineData("""{ "color": "#FF8800", "devices": ["simulated-fan"] }""")]
    [InlineData("""{ "color": "#FF8800", "colorLoop": "regenboog" }""")]
    [InlineData("""{ "color": "#FF8800", "colorLoop": { "colors": ["#FF0000", "#00FF00"], "spread": "ja" } }""")]
    [InlineData("""{ "color": "#FF8800", "effectColors": "blauw" }""")]
    [InlineData("""{ "color": "#FF8800", "effectColors": { "fire": "blauw", "comet": ["#0000FF"] } }""")]
    public void LoadOrCreate_PartOfTheWrongShape_LeavesOutOnlyThatPart(string content)
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        File.WriteAllText(path, content);

        var settings = store.LoadOrCreate();

        Assert.Equal(new RgbColor(255, 136, 0), settings.Color);
        Assert.False(File.Exists(store.BrokenFilePath));
    }

    // One color that does not read must not cost the rest of the lighting in the file.
    [Theory]
    [InlineData("\"purple\"")]
    [InlineData("42")]
    [InlineData("null")]
    [InlineData("""{ "r": 255 }""")]
    public void LoadOrCreate_ColorThatDoesNotRead_TakesTheDefaultColorAndKeepsTheRest(string color)
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        File.WriteAllText(path, $$"""
            {
              "color": {{color}},
              "brightness": 0.4,
              "devices": { "simulated-fan": { "color": {{color}}, "brightness": 0.25 } }
            }
            """);

        var settings = store.LoadOrCreate();

        Assert.Equal(EngineSettings.CreateDefault().Color, settings.Color);
        Assert.Equal(0.4, settings.Brightness);
        var fan = Assert.Single(settings.Devices!).Value!;
        Assert.Equal(EngineSettings.CreateDefault().Color, fan.Color);
        Assert.Equal(0.25, fan.Brightness);
        Assert.False(File.Exists(store.BrokenFilePath));
    }

    [Fact]
    public void LoadOrCreate_LedColorThatDoesNotRead_FollowsTheDeviceColor()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        File.WriteAllText(path, """{ "ledColors": { "simulated-fan": ["#FF0000", "purple", 42, null, "#0000FF"] } }""");

        var colors = Assert.Single(store.LoadOrCreate().LedColors!).Value;

        Assert.Equal([new RgbColor(255, 0, 0), null, null, null, new RgbColor(0, 0, 255)], colors);
        Assert.False(File.Exists(store.BrokenFilePath));
    }

    [Fact]
    public void LoadOrCreate_LoopColorThatDoesNotRead_LeavesItOutOfTheLoop()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        File.WriteAllText(path, """{ "colorLoop": { "colors": ["#FF0000", "purple", "#00FF00", "#0000FF"], "spread": false } }""");

        var loop = store.LoadOrCreate().ToDeviceLighting().Loop;

        Assert.Equal(new ColorLoop([new RgbColor(255, 0, 0), new RgbColor(0, 255, 0), new RgbColor(0, 0, 255)], Spread: false), loop);
    }

    // Two colors are the least a loop has; with one left it takes the default colors, as a short list does.
    [Fact]
    public void LoadOrCreate_LoopWithTooFewColorsThatRead_TakesTheDefaultLoop()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        File.WriteAllText(path, """{ "colorLoop": { "colors": ["#FF0000", "purple"] } }""");

        Assert.Equal(ColorLoop.Default, store.LoadOrCreate().ToDeviceLighting().Loop);
    }

    // Twelve colors are the most a loop or the list of an effect has; with thirteen the loop takes
    // the default colors and the effect its default, as a version that took eight did with nine.
    [Fact]
    public void LoadOrCreate_TwelveColors_ReadsThem()
    {
        var path = _directory.File("settings.json");
        var twelve = HexList(Twelve);
        File.WriteAllText(path, $$"""{ "colorLoop": { "colors": {{twelve}}, "spread": false }, "effectColors": { "comet": {{twelve}} } }""");

        var lighting = new JsonSettingsStore(path).LoadOrCreate().ToDeviceLighting();

        Assert.Equal(new ColorLoop(Twelve, Spread: false), lighting.Loop);
        Assert.Equal(EffectColors.None.With(EffectIds.Comet, Twelve), lighting.EffectColors);
    }

    [Fact]
    public void LoadOrCreate_ThirteenColors_TakesTheDefaults()
    {
        var path = _directory.File("settings.json");
        var thirteen = HexList([.. Twelve, Red]);
        File.WriteAllText(path, $$"""{ "colorLoop": { "colors": {{thirteen}}, "spread": false }, "effectColors": { "comet": {{thirteen}}, "fire": ["#0000FF"] } }""");

        var lighting = new JsonSettingsStore(path).LoadOrCreate().ToDeviceLighting();

        Assert.Equal(ColorLoop.Default with { Spread = false }, lighting.Loop);
        Assert.Equal(EffectColors.None.With(EffectIds.Fire, [Blue]), lighting.EffectColors);
    }

    // Only the colors that read count: thirteen with one that does not are twelve.
    [Fact]
    public void LoadOrCreate_ThirteenColorsOfWhichOneDoesNotRead_ReadsTheTwelve()
    {
        var path = _directory.File("settings.json");
        var list = HexList(Twelve).Replace("[", "[\"purple\", ", StringComparison.Ordinal);
        File.WriteAllText(path, $$"""{ "colorLoop": { "colors": {{list}} } }""");

        Assert.Equal(new ColorLoop(Twelve), new JsonSettingsStore(path).LoadOrCreate().ToDeviceLighting().Loop);
    }

    [Fact]
    public void LoadOrCreate_EffectColorThatDoesNotRead_LeavesItOutOfTheList()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        File.WriteAllText(path, """{ "effectColors": { "fire": ["#000040", "purple", 42, "#0000FF"], "comet": ["purple"] } }""");

        var colors = store.LoadOrCreate().ToDeviceLighting().EffectColors;

        Assert.Equal(EffectColors.None.With(EffectIds.Fire, [new RgbColor(0, 0, 64), new RgbColor(0, 0, 255)]), colors);
        Assert.False(File.Exists(store.BrokenFilePath));
    }

    [Fact]
    public void LoadOrCreate_EffectListOfTheWrongShape_KeepsTheOtherLists()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "effectColors": { "fire": "blauw", "comet": ["#0000FF"] } }""");

        var colors = new JsonSettingsStore(path).LoadOrCreate().ToDeviceLighting().EffectColors;

        Assert.Equal(EffectColors.None.With(EffectIds.Comet, [new RgbColor(0, 0, 255)]), colors);
    }

    [Fact]
    public void Save_AfterAColorThatDidNotRead_WritesTheRestBack()
    {
        var path = _directory.File("settings.json");
        var store = new JsonSettingsStore(path);
        File.WriteAllText(path, """{ "color": "purple", "brightness": 0.4, "ledColors": { "simulated-fan": ["purple", "#0000FF"] } }""");

        store.Save(store.LoadOrCreate());

        var json = File.ReadAllText(path);
        Assert.Contains("\"brightness\": 0.4", json);
        Assert.DoesNotContain("purple", json);
        Assert.Equal([null, new RgbColor(0, 0, 255)], Assert.Single(store.LoadOrCreate().LedColors!).Value);
    }

    [Fact]
    public void LoadOrCreate_FileWithNull_ReturnsDefaultsAndKeepsFile()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, "null");

        var store = new JsonSettingsStore(path);

        Assert.Equal(EngineSettings.CreateDefault(), store.LoadOrCreate());
        Assert.Equal("null", File.ReadAllText(path));
        Assert.False(File.Exists(store.BrokenFilePath));
    }

    [Fact]
    public void LoadOrCreate_DirectoryCannotBeCreated_ReturnsDefaults()
    {
        var blocker = _directory.File("blocker");
        File.WriteAllText(blocker, "a file where the settings directory should be");

        var settings = new JsonSettingsStore(Path.Combine(blocker, "settings.json")).LoadOrCreate();

        Assert.Equal(EngineSettings.CreateNew(), settings);
    }

    [Fact]
    public void LoadOrCreate_FileCannotBeRead_ReturnsDefaultsAndKeepsFile()
    {
        var path = _directory.File("settings.json");
        File.WriteAllText(path, """{ "color": "#00FF00" }""");
        DenyReadForCurrentUser(path);

        var settings = new JsonSettingsStore(path).LoadOrCreate();

        Assert.Equal(EngineSettings.CreateDefault() with { AutoStartChosen = null }, settings);
        Assert.True(File.Exists(path));
    }

    // ["#FF0000", "#FF8000", ...] for a list of colors in a JSON file.
    private static string HexList(IEnumerable<RgbColor> colors) => $"[{string.Join(", ", colors.Select(color => $"\"{color.ToHex()}\""))}]";

    // Others may read the file, but not move or delete it.
    private static FileStream HoldWithoutDelete(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read);

    private static void DenyReadForCurrentUser(string path)
    {
        var file = new FileInfo(path);
        var security = file.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!,
            FileSystemRights.ReadData,
            AccessControlType.Deny));
        file.SetAccessControl(security);
    }
}
