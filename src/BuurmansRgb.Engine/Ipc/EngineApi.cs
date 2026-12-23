using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.Engine.AutoStart;
using BuurmansRgb.Engine.Hotkeys;
using BuurmansRgb.Engine.Lighting;
using BuurmansRgb.Engine.Power;
using BuurmansRgb.Engine.Profiles;
using BuurmansRgb.Engine.Programs;
using BuurmansRgb.Engine.Settings;
using BuurmansRgb.Engine.Sharing;
using BuurmansRgb.Providers.Wled;

namespace BuurmansRgb.Engine.Ipc;

// One instance per connected UI, so disposing it stops the frames for that UI only.
// LightingController checks the input; its ArgumentException reaches the UI as an RPC error.
internal sealed class EngineApi : IEngineApi, IDisposable
{
    private readonly LightingController _lighting;
    private readonly ZoneLengthKeeper _zoneLengths;
    private readonly ProfileLibrary _profiles;
    private readonly SimulatedDevicesSwitch _simulatedDevices;
    private readonly IServerStatusSource _openRgb;
    private readonly SettingsSaveEvents? _saveEvents;
    private readonly AutoPause? _autoPause;
    private readonly ProfileTimer? _profileTimer;
    private readonly AllOnOffHotkeys? _hotkeys;
    private readonly CustomColorList? _customColors;
    private readonly ZoneCounter? _zoneCounter;
    private readonly CustomEffectLibrary? _customEffects;
    private readonly AutoStartSwitch? _autoStart;
    private readonly Action? _restart;
    private readonly OtherRgbSoftwareCheck? _otherRgbSoftware;
    private readonly ISettingsTransfer? _settingsTransfer;
    private readonly WledDeviceProvider? _wled;
    private readonly IScreenFrameSource? _screenFrames;
    private readonly SceneSharing _sharing;
    private readonly PreviewFrames _frames;

    // Every event of the engine the api passes on, each as how it listens and how it stops, so the
    // constructor and Dispose go through the same list.
    private readonly (Action Listen, Action StopListening)[] _listeners;

    // The devices the app shows, or null for all; replaced as a whole, read by the frame timer.
    private volatile IReadOnlySet<string>? _frameDevices;

    public EngineApi(EngineServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _settingsTransfer = services.SettingsTransfer;
        _wled = services.Wled;
        _screenFrames = services.ScreenFrames;
        _sharing = new SceneSharing(services.Profiles, services.Lighting, services.CustomEffects);
        _restart = services.Restart;
        _otherRgbSoftware = services.OtherRgbSoftware;
        _zoneCounter = services.ZoneCounter;
        _customEffects = services.CustomEffects;
        _autoStart = services.AutoStart;
        _autoPause = services.AutoPause;
        _profileTimer = services.ProfileTimer;
        _hotkeys = services.Hotkeys;
        _customColors = services.CustomColors;
        _lighting = services.Lighting;
        _zoneLengths = services.ZoneLengths;
        _profiles = services.Profiles;
        _simulatedDevices = services.SimulatedDevices;
        _openRgb = services.OpenRgb;
        _saveEvents = services.SaveEvents;
        _frames = new PreviewFrames(_lighting.GetOutput, output => FrameRendered?.Invoke(this, ToFrame(output, _frameDevices)), services.Time);
        _listeners =
        [
            (() => _lighting.Rendered += OnRendered, () => _lighting.Rendered -= OnRendered),
            (() => _lighting.DevicesChanged += OnDevicesChanged, () => _lighting.DevicesChanged -= OnDevicesChanged),
            (() => _lighting.ZonesAlikeChanged += OnDevicesChanged, () => _lighting.ZonesAlikeChanged -= OnDevicesChanged),
            (() => _openRgb.StatusChanged += OnOpenRgbStatusChanged, () => _openRgb.StatusChanged -= OnOpenRgbStatusChanged),
            (() => _lighting.PauseChanged += OnPauseChanged, () => _lighting.PauseChanged -= OnPauseChanged),
            (() => _lighting.LightingChanged += OnLightingChanged, () => _lighting.LightingChanged -= OnLightingChanged),
            (() => _saveEvents?.Saved += OnSaved, () => _saveEvents?.Saved -= OnSaved),
            (() => _profiles.Changed += OnProfilesChanged, () => _profiles.Changed -= OnProfilesChanged),
            (() => _simulatedDevices.ModeChanged += OnOptionsChanged, () => _simulatedDevices.ModeChanged -= OnOptionsChanged),
            (() => _simulatedDevices.HadRealDevicesChanged += OnOptionsChanged, () => _simulatedDevices.HadRealDevicesChanged -= OnOptionsChanged),
            (() => _lighting.FramesPerSecondChanged += OnOptionsChanged, () => _lighting.FramesPerSecondChanged -= OnOptionsChanged),
            (() => _lighting.PausedLightsChanged += OnOptionsChanged, () => _lighting.PausedLightsChanged -= OnOptionsChanged),
            (() => _lighting.SceneFadeChanged += OnOptionsChanged, () => _lighting.SceneFadeChanged -= OnOptionsChanged),
            (() => _autoPause?.EnabledChanged += OnOptionsChanged, () => _autoPause?.EnabledChanged -= OnOptionsChanged),
            (() => _profileTimer?.CatchUpChanged += OnOptionsChanged, () => _profileTimer?.CatchUpChanged -= OnOptionsChanged),
            (() => _hotkeys?.EnabledChanged += OnOptionsChanged, () => _hotkeys?.EnabledChanged -= OnOptionsChanged),
            (() => _customColors?.Changed += OnOptionsChanged, () => _customColors?.Changed -= OnOptionsChanged),
            (() => _lighting.CountChanged += OnCountChanged, () => _lighting.CountChanged -= OnCountChanged),
            (() => _customEffects?.Changed += OnCustomEffectsChanged, () => _customEffects?.Changed -= OnCustomEffectsChanged),
            (() => _autoStart?.Changed += OnOptionsChanged, () => _autoStart?.Changed -= OnOptionsChanged),
            (() => _otherRgbSoftware?.Changed += OnOtherRgbSoftwareChanged, () => _otherRgbSoftware?.Changed -= OnOtherRgbSoftwareChanged),
            (() => _wled?.StatusesChanged += OnWledDevicesChanged, () => _wled?.StatusesChanged -= OnWledDevicesChanged),
            (() => _screenFrames?.MonitorsChanged += OnScreenMonitorsChanged, () => _screenFrames?.MonitorsChanged -= OnScreenMonitorsChanged),
        ];
        foreach (var (listen, _) in _listeners)
        {
            listen();
        }
    }

    public event EventHandler<LightingFrame>? FrameRendered;

    public event EventHandler? DevicesChanged;

    public event EventHandler<SettingsSaveResult>? SettingsSaved;

    public event EventHandler<ServerStatus>? OpenRgbStatusChanged;

    public event EventHandler<PauseReasons>? PauseChanged;

    public event EventHandler? LightingChanged;

    public event EventHandler? ProfilesChanged;

    public event EventHandler? OptionsChanged;

    public event EventHandler<ZoneCountInfo>? ZoneCountChanged;

    public event EventHandler? CustomEffectsChanged;

    public event EventHandler? OtherRgbSoftwareChanged;

    public event EventHandler? WledDevicesChanged;

    public event EventHandler? ScreenMonitorsChanged;

    // Zones alike is read after the devices; when it changes in between, DevicesChanged follows.
    public Task<IReadOnlyList<DeviceInfo>> GetDevicesAsync(CancellationToken ct = default)
    {
        var devices = _lighting.Devices;
        var zonesAlike = _lighting.ZonesAlike;
        return Task.FromResult<IReadOnlyList<DeviceInfo>>([.. devices.Select(device => DeviceInfo.From(device, zonesAlike.Contains(device.Id)))]);
    }

    public Task<IReadOnlyList<string>> GetEffectsAsync(CancellationToken ct = default) => Task.FromResult(EffectCatalog.Ids);

    // Without the library (in tests) there are none, and none can be saved.
    public Task<IReadOnlyList<CustomEffect>> GetCustomEffectsAsync(CancellationToken ct = default) =>
        Task.FromResult(_customEffects?.Effects ?? []);

    public Task<CustomEffect> SaveCustomEffectAsync(CustomEffect effect, CancellationToken ct = default) =>
        Task.FromResult(CustomEffectsOrThrow().Save(effect));

    public Task DeleteCustomEffectAsync(string id, CancellationToken ct = default)
    {
        CustomEffectsOrThrow().Delete(id);
        return Task.CompletedTask;
    }

    public Task<LightingInfo> GetLightingAsync(string? deviceId, CancellationToken ct = default) =>
        Task.FromResult(ToInfo(_lighting.GetLighting(deviceId)));

    public Task<IReadOnlyList<DeviceLightingInfo>> GetAllLightingAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<DeviceLightingInfo>>([.. _lighting.GetAllLighting().Select(device => new DeviceLightingInfo(device.DeviceId, ToInfo(device.Lighting)))]);

    public Task<LightingFrame> GetFrameAsync(CancellationToken ct = default) => Task.FromResult(ToFrame(_lighting.GetOutput()));

    public Task SetFramesWantedAsync(bool wanted, CancellationToken ct = default)
    {
        _frames.Wanted = wanted;
        return Task.CompletedTask;
    }

    public Task SetFrameDevicesAsync(IReadOnlyList<string>? deviceIds, CancellationToken ct = default)
    {
        _frameDevices = deviceIds is null ? null : new HashSet<string>(deviceIds, StringComparer.Ordinal);
        return Task.CompletedTask;
    }

    public Task SetColorAsync(string? deviceId, RgbColor color, CancellationToken ct = default)
    {
        _lighting.SetLighting(deviceId, lighting => lighting with { Color = color });
        return Task.CompletedTask;
    }

    public Task SetBrightnessAsync(string? deviceId, double brightness, CancellationToken ct = default)
    {
        _lighting.SetLighting(deviceId, lighting => lighting with { Brightness = brightness });
        return Task.CompletedTask;
    }

    public Task SetEffectAsync(string? deviceId, string effectId, CancellationToken ct = default)
    {
        if (effectId == EffectIds.Screen && !CanShowScreen(deviceId))
        {
            throw new ArgumentException("Only a WLED shows the screen effect.", nameof(deviceId));
        }

        _lighting.SetLighting(deviceId, lighting => lighting with { EffectId = effectId });
        return Task.CompletedTask;
    }

    public Task SetOnAsync(string? deviceId, bool on, CancellationToken ct = default)
    {
        if (deviceId is null)
        {
            _lighting.SetAllOn(on);
        }
        else
        {
            _lighting.SetLighting(deviceId, lighting => lighting with { On = on });
        }

        return Task.CompletedTask;
    }

    public Task SetSpeedAsync(string? deviceId, double speed, CancellationToken ct = default)
    {
        _lighting.SetLighting(deviceId, lighting => lighting with { Speed = speed });
        return Task.CompletedTask;
    }

    public Task SetDirectionAsync(string? deviceId, int? degrees, CancellationToken ct = default)
    {
        _lighting.SetLighting(deviceId, lighting => lighting with { Direction = degrees });
        return Task.CompletedTask;
    }

    public Task SetScreenLayoutAsync(string deviceId, ScreenLayout layout, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(deviceId);
        ArgumentNullException.ThrowIfNull(layout);
        _lighting.SetLighting(deviceId, lighting => lighting with { Screen = layout });
        return Task.CompletedTask;
    }

    // A copy of the colors, so the caller cannot change the loop afterwards.
    public Task SetColorLoopAsync(string? deviceId, IReadOnlyList<RgbColor> colors, bool spread, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(colors);
        var loop = new ColorLoop([.. colors], spread);
        _lighting.SetLighting(deviceId, lighting => lighting with { Loop = loop });
        return Task.CompletedTask;
    }

    // With copies the colors, so the caller cannot change them afterwards either.
    public Task SetEffectColorsAsync(string? deviceId, string effectId, IReadOnlyList<RgbColor> colors, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(colors);
        EffectColors.ThrowIfNotTaken(effectId);
        _lighting.SetLighting(deviceId, lighting => lighting with { EffectColors = lighting.EffectColors.With(effectId, colors) });
        return Task.CompletedTask;
    }

    public Task ClearEffectColorsAsync(string? deviceId, string effectId, CancellationToken ct = default)
    {
        EffectColors.ThrowIfNotTaken(effectId);
        _lighting.SetLighting(deviceId, lighting => lighting with { EffectColors = lighting.EffectColors.Without(effectId) });
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<RgbColor>> GetLedColorsAsync(string deviceId, CancellationToken ct = default) =>
        Task.FromResult(_lighting.GetLedColors(deviceId));

    public Task SetLedColorsAsync(string deviceId, int firstLed, IReadOnlyList<RgbColor> colors, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(colors);
        _lighting.SetLedColors(deviceId, firstLed, colors);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<RgbColor?>> GetOverlayAsync(string deviceId, CancellationToken ct = default) =>
        Task.FromResult(_lighting.GetOverlay(deviceId));

    public Task SetOverlayAsync(string deviceId, int firstLed, IReadOnlyList<RgbColor?> colors, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(colors);
        _lighting.SetOverlay(deviceId, firstLed, colors);
        return Task.CompletedTask;
    }

    // Through the counter when there is one, so a count of the zone ends with this length.
    public Task ResizeZoneAsync(string deviceId, int zoneIndex, int ledCount, CancellationToken ct = default)
    {
        if (_zoneCounter is { } counter)
        {
            counter.ResizeZone(deviceId, zoneIndex, ledCount);
        }
        else
        {
            _zoneLengths.ResizeZone(deviceId, zoneIndex, ledCount);
        }

        return Task.CompletedTask;
    }

    public Task SetZonesAlikeAsync(string deviceId, bool alike, CancellationToken ct = default)
    {
        _lighting.SetZonesAlike(deviceId, alike);
        return Task.CompletedTask;
    }

    public Task FlashDeviceAsync(string deviceId, CancellationToken ct = default)
    {
        _lighting.Flash(deviceId);
        return Task.CompletedTask;
    }

    public Task FlashZoneAsync(string deviceId, int zoneIndex, CancellationToken ct = default)
    {
        _lighting.FlashZone(deviceId, zoneIndex);
        return Task.CompletedTask;
    }

    public Task ShowFirstLedAsync(string deviceId, CancellationToken ct = default)
    {
        _lighting.ShowFirstLed(deviceId);
        return Task.CompletedTask;
    }

    // This UI is the owner of the count it starts, so the count stops when it goes. Without the
    // counter (in tests) nothing is counted.
    public Task StartZoneCountAsync(string deviceId, int zoneIndex, int ledsPerSecond, CancellationToken ct = default)
    {
        _zoneCounter?.Start(deviceId, zoneIndex, ledsPerSecond, owner: this);
        return Task.CompletedTask;
    }

    public Task SetZoneCountAsync(string deviceId, int zoneIndex, ZoneCountChange change, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(change);
        _zoneCounter?.Change(deviceId, zoneIndex, change);
        return Task.CompletedTask;
    }

    public Task StopZoneCountAsync(string deviceId, int zoneIndex, CancellationToken ct = default)
    {
        _zoneCounter?.Stop(deviceId, zoneIndex);
        return Task.CompletedTask;
    }

    public Task<ZoneCountInfo> GetZoneCountAsync(CancellationToken ct = default) => Task.FromResult(_lighting.CurrentZoneCount);

    // A count stops first and gives its zone its length back, so the new list has the zone as the
    // user knows it.
    // "Verversen" also looks for other RGB software again, as that may be why a device does not
    // show its color; a few milliseconds before the search, which takes far longer.
    public async Task<bool> RescanDevicesAsync(CancellationToken ct = default) =>
        await RescanDevicesWithOutcomeAsync(ct) != RescanOutcome.Unreachable;

    public Task<RescanOutcome> RescanDevicesWithOutcomeAsync(CancellationToken ct = default)
    {
        _zoneCounter?.StopAll();
        _otherRgbSoftware?.Check();
        return _lighting.RescanDevicesAsync(ct);
    }

    // Without the check (in tests) there is none.
    public Task<IReadOnlyList<OtherRgbSoftware>> GetOtherRgbSoftwareAsync(CancellationToken ct = default) =>
        Task.FromResult(_otherRgbSoftware?.Shown ?? []);

    public Task DismissOtherRgbSoftwareAsync(string id, CancellationToken ct = default)
    {
        (_otherRgbSoftware ?? throw new InvalidOperationException("This engine does not look for other RGB software.")).Dismiss(id);
        return Task.CompletedTask;
    }

    // Without the provider (in tests) there are none, and none can be added.
    public Task<IReadOnlyList<WledDeviceInfo>> GetWledDevicesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<WledDeviceInfo>>(
            [.. (_wled?.Statuses ?? []).Select(status => new WledDeviceInfo(status.Host, status.Id, status.Name, status.LedCount, status.IsReachable))]);

    public async Task<WledProbeResult> TryWledAsync(string address, CancellationToken ct = default) =>
        ToProbeResult(await WledOrThrow().TryAsync(address ?? throw new ArgumentNullException(nameof(address)), ct));

    public async Task<WledProbeResult> AddWledAsync(string address, CancellationToken ct = default) =>
        ToProbeResult(await WledOrThrow().AddAsync(address ?? throw new ArgumentNullException(nameof(address)), ct));

    public Task RemoveWledAsync(string idOrHost, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(idOrHost);
        _wled?.Remove(idOrHost);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ScreenMonitor>> GetScreenMonitorsAsync(CancellationToken ct = default) =>
        Task.FromResult(_screenFrames?.Monitors ?? []);

    // On the IPC thread of this call: the events of what the restore changes go out before the answer.
    public Task<byte[]> ExportSettingsAsync(CancellationToken ct = default) =>
        Task.FromResult(SettingsTransferOrThrow().Export());

    public Task<SettingsRestoreResult> RestoreSettingsAsync(byte[] archive, CancellationToken ct = default) =>
        Task.FromResult(SettingsTransferOrThrow().Restore(archive ?? throw new ArgumentNullException(nameof(archive))));

    public Task<byte[]> ExportSceneAsync(string name, CancellationToken ct = default) => Task.FromResult(_sharing.ExportScene(name));

    public Task<byte[]> ExportCustomEffectAsync(string id, CancellationToken ct = default) => Task.FromResult(_sharing.ExportEffect(id));

    // On the IPC thread of this call, as RestoreSettingsAsync: ProfilesChanged and
    // CustomEffectsChanged go out before the answer.
    public Task<ShareImportResult> ImportSharedAsync(byte[] json, CancellationToken ct = default) =>
        Task.FromResult(_sharing.Import(json ?? throw new ArgumentNullException(nameof(json))));

    public Task<int> GetProcessIdAsync(CancellationToken ct = default) => Task.FromResult(Environment.ProcessId);

    public Task<ServerStatus> GetOpenRgbStatusAsync(CancellationToken ct = default) => Task.FromResult(_openRgb.Status);

    public Task<PauseReasons> GetPauseAsync(CancellationToken ct = default) => Task.FromResult(_lighting.Pause);

    public Task ResumeEffectsAsync(CancellationToken ct = default)
    {
        _lighting.SetPaused(PauseReasons.Manual, false);
        return Task.CompletedTask;
    }

    // restart is what a click on "Herstarten" in the tray menu does (Program gives it); the answer
    // goes out before the restart gets anywhere, so the app hears it before it is closed.
    public Task RestartAsync(CancellationToken ct = default)
    {
        _restart?.Invoke();
        return Task.CompletedTask;
    }

    public Task<SimulatedDevicesMode> GetSimulatedDevicesAsync(CancellationToken ct = default) => Task.FromResult(_simulatedDevices.Mode);

    public Task SetSimulatedDevicesAsync(SimulatedDevicesMode mode, CancellationToken ct = default)
    {
        _simulatedDevices.Mode = mode;
        return Task.CompletedTask;
    }

    public Task<bool> GetHadRealDevicesAsync(CancellationToken ct = default) => Task.FromResult(_simulatedDevices.HadRealDevices);

    public Task<int> GetFramesPerSecondAsync(CancellationToken ct = default) => Task.FromResult(_lighting.FramesPerSecond);

    public Task SetFramesPerSecondAsync(int framesPerSecond, CancellationToken ct = default)
    {
        _lighting.FramesPerSecond = framesPerSecond;
        return Task.CompletedTask;
    }

    // Without AutoPause (in tests) there is nothing to pause, so it reads as off.
    public Task<bool> GetPauseOnLockAndSleepAsync(CancellationToken ct = default) => Task.FromResult(_autoPause?.Enabled ?? false);

    public Task SetPauseOnLockAndSleepAsync(bool enabled, CancellationToken ct = default)
    {
        _autoPause?.Enabled = enabled;
        return Task.CompletedTask;
    }

    public Task<PausedLightsMode> GetPausedLightsAsync(CancellationToken ct = default) => Task.FromResult(_lighting.PausedLights);

    // A mode this version does not know, from a newer settings app, keeps the last frame.
    public Task SetPausedLightsAsync(PausedLightsMode mode, CancellationToken ct = default)
    {
        _lighting.PausedLights = Enum.IsDefined(mode) ? mode : PausedLightsMode.Keep;
        return Task.CompletedTask;
    }

    public Task<TimeSpan> GetSceneFadeAsync(CancellationToken ct = default) => Task.FromResult(_lighting.SceneFade);

    public Task SetSceneFadeAsync(TimeSpan fade, CancellationToken ct = default)
    {
        _lighting.SceneFade = fade;
        return Task.CompletedTask;
    }

    // Without the timer (in tests) no scene loads at its time, so it reads as off.
    public Task<bool> GetCatchUpSceneTimesAsync(CancellationToken ct = default) => Task.FromResult(_profileTimer?.CatchUp ?? false);

    public Task SetCatchUpSceneTimesAsync(bool enabled, CancellationToken ct = default)
    {
        _profileTimer?.CatchUp = enabled;
        return Task.CompletedTask;
    }

    // Without the hotkeys (in tests) no key does anything, so they read as off. The tray registers
    // or frees the keys when they change.
    public Task<bool> GetHotkeysAsync(CancellationToken ct = default) => Task.FromResult(_hotkeys?.Enabled ?? false);

    public Task SetHotkeysAsync(bool enabled, CancellationToken ct = default)
    {
        _hotkeys?.Enabled = enabled;
        return Task.CompletedTask;
    }

    // Without the switch (in tests) Windows starts no engine, so it reads as off and cannot change.
    public Task<bool> GetAutoStartAsync(CancellationToken ct = default) => Task.FromResult(_autoStart?.IsEnabled ?? false);

    public Task<bool> SetAutoStartAsync(bool enabled, CancellationToken ct = default) =>
        Task.FromResult(_autoStart?.TrySetEnabled(enabled) ?? false);

    // Without the list (in tests) nothing is kept, so there are none.
    public Task<IReadOnlyList<RgbColor>> GetCustomColorsAsync(CancellationToken ct = default) =>
        Task.FromResult(_customColors?.Colors ?? []);

    public Task SetCustomColorsAsync(IReadOnlyList<RgbColor> colors, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(colors);
        CustomColorList.ThrowIfTooMany(colors);
        _customColors?.Colors = colors;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> GetProfilesAsync(CancellationToken ct = default) => Task.FromResult(_profiles.SceneNames);

    public Task SaveProfileAsync(string name, CancellationToken ct = default)
    {
        _profiles.Save(name);
        return Task.CompletedTask;
    }

    public Task LoadProfileAsync(string name, CancellationToken ct = default)
    {
        _profiles.Load(name);
        return Task.CompletedTask;
    }

    public Task DeleteProfileAsync(string name, CancellationToken ct = default)
    {
        _profiles.Delete(name);
        return Task.CompletedTask;
    }

    public Task<string?> GetActiveProfileAsync(CancellationToken ct = default) => Task.FromResult(_profiles.ActiveName);

    public Task<LightingInfo> GetProfileLightingAsync(string name, CancellationToken ct = default) =>
        Task.FromResult(ToInfo(_profiles.GetLook(name)));

    public Task<IReadOnlyList<string>?> GetProfileDevicesAsync(string name, CancellationToken ct = default) =>
        Task.FromResult(_profiles.GetDevices(name));

    public Task SetProfileDevicesAsync(string name, IReadOnlyList<string>? deviceIds, CancellationToken ct = default)
    {
        _profiles.SetDevices(name, deviceIds);
        return Task.CompletedTask;
    }

    public Task<SceneAutomation> GetProfileAutomationAsync(string name, CancellationToken ct = default) =>
        Task.FromResult(_profiles.GetAutomation(name));

    public Task SetProfileAutomationAsync(string name, SceneAutomation automation, CancellationToken ct = default)
    {
        _profiles.SetAutomation(name, automation);
        return Task.CompletedTask;
    }

    public Task<WholeHouseTimes> GetWholeHouseTimesAsync(CancellationToken ct = default) => Task.FromResult(_profiles.GetWholeHouseTimes());

    public Task SetWholeHouseTimesAsync(WholeHouseTimes times, CancellationToken ct = default)
    {
        _profiles.SetWholeHouseTimes(times);
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        foreach (var (_, stopListening) in _listeners)
        {
            stopListening();
        }

        _frames.Dispose();

        // The settings app that counted went, so nobody can stop the count any more.
        _zoneCounter?.StopFor(this);
    }

    private bool CanShowScreen(string? deviceId) =>
        _lighting.Devices.Any(device => device.Id == deviceId && device.IsWled);

    // The wire formats are made here, so the lighting model does not know them, and outside the
    // controller's lock.
    private static LightingInfo ToInfo(DeviceLighting lighting) =>
        new(lighting.Color, lighting.Brightness, lighting.EffectId, lighting.Speed, lighting.Loop, lighting.On, lighting.EffectColors, lighting.Direction, lighting.Screen);

    private static LightingFrame ToFrame(LightingOutput output, IReadOnlySet<string>? devices = null) =>
        new(output.Sequence, [.. output.Devices
            .Where(device => devices is null || devices.Contains(device.DeviceId))
            .Select(device => DeviceFrame.FromColors(device.DeviceId, device.Colors))]);

    private void OnDevicesChanged(object? sender, EventArgs e) => DevicesChanged?.Invoke(this, EventArgs.Empty);

    private void OnSaved(object? sender, bool succeeded) => SettingsSaved?.Invoke(this, new SettingsSaveResult(succeeded));

    private void OnOpenRgbStatusChanged(object? sender, ServerStatus status) => OpenRgbStatusChanged?.Invoke(this, status);

    private void OnPauseChanged(object? sender, PauseReasons pause) => PauseChanged?.Invoke(this, pause);

    private void OnLightingChanged(object? sender, EventArgs e) => LightingChanged?.Invoke(this, EventArgs.Empty);

    private void OnProfilesChanged(object? sender, EventArgs e) => ProfilesChanged?.Invoke(this, EventArgs.Empty);

    private void OnOptionsChanged(object? sender, EventArgs e) => OptionsChanged?.Invoke(this, EventArgs.Empty);

    private void OnCustomEffectsChanged(object? sender, EventArgs e) => CustomEffectsChanged?.Invoke(this, EventArgs.Empty);

    private void OnOtherRgbSoftwareChanged(object? sender, EventArgs e) => OtherRgbSoftwareChanged?.Invoke(this, EventArgs.Empty);

    private void OnWledDevicesChanged(object? sender, EventArgs e) => WledDevicesChanged?.Invoke(this, EventArgs.Empty);

    private void OnScreenMonitorsChanged() => ScreenMonitorsChanged?.Invoke(this, EventArgs.Empty);

    private CustomEffectLibrary CustomEffectsOrThrow() =>
        _customEffects ?? throw new InvalidOperationException("This engine keeps no own effects.");

    private ISettingsTransfer SettingsTransferOrThrow() =>
        _settingsTransfer ?? throw new InvalidOperationException("This engine cannot back up its settings.");

    private WledDeviceProvider WledOrThrow() =>
        _wled ?? throw new InvalidOperationException("This engine has no WLEDs.");

    private static WledProbeResult ToProbeResult(WledCheck check) =>
        new(
            check.Outcome switch
            {
                WledCheckOutcome.Found => WledProbeOutcome.Found,
                WledCheckOutcome.Added => WledProbeOutcome.Added,
                WledCheckOutcome.AlreadyAdded => WledProbeOutcome.AlreadyAdded,
                WledCheckOutcome.InvalidAddress => WledProbeOutcome.InvalidAddress,
                WledCheckOutcome.Unreachable => WledProbeOutcome.Unreachable,
                WledCheckOutcome.NotWled => WledProbeOutcome.NotWled,
                _ => throw new ArgumentOutOfRangeException(nameof(check), check.Outcome, null),
            },
            check.Name,
            check.LedCount);

    // On the render thread at each step of a count, and on an IPC thread at a change; the state is
    // only read for a listener. Two threads can send their states in another order than the
    // changes; ZoneCountInfo.Sequence lets the app drop the older one.
    private void OnCountChanged(object? sender, EventArgs e)
    {
        if (ZoneCountChanged is { } handler)
        {
            handler(this, _lighting.CurrentZoneCount);
        }
    }

    // Nothing is copied on the render thread; PreviewFrames copies the latest output later.
    private void OnRendered(object? sender, EventArgs e)
    {
        if (FrameRendered is not null)
        {
            _frames.Rendered();
        }
    }
}
