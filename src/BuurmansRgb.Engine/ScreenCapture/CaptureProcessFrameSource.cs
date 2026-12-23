using BuurmansRgb.Core;
using BuurmansRgb.Screen.Protocol;

namespace BuurmansRgb.Engine.ScreenCapture;

// Captures the monitors in a process of its own, that runs only while a monitor is followed.
// Two locks: _processLock while the process starts, stops or gets a command, which can take
// seconds, and _lock for the rest, which is only held shortly. Never take _processLock inside _lock.
internal sealed class CaptureProcessFrameSource : IScreenFrameSource, IDisposable
{
    internal static readonly TimeSpan FirstRestartDelay = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan MaximumRestartDelay = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan HealthyPeriod = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan SettleDelay = TimeSpan.FromSeconds(2);
    internal static readonly TimeSpan MissingMonitorDelay = TimeSpan.FromSeconds(10);

    private const int MaximumSlots = byte.MaxValue + 1;

    private readonly ICaptureProcessStarter _starter;
    private readonly IMonitorEvents _monitorEvents;
    private readonly Func<IReadOnlyList<ScreenMonitor>?> _readMonitors;
    private readonly TimeProvider _timeProvider;
    private readonly CaptureProcessLog _log;
    private readonly ITimer _restartTimer;
    private readonly ITimer _monitorTimer;
    private readonly Lock _processLock = new();
    private readonly Lock _lock = new();

    // Under _processLock.
    private string? _sentLine;
    private long _startedAt;
    private TimeSpan _restartDelay;
    private bool _isWaitingToRestart;

    // Under _lock. The place in _slots is the number the process uses for that monitor.
    private readonly List<FollowedMonitor> _slots = [];
    private IReadOnlyList<ScreenMonitor>? _monitors;
    private HashSet<string> _wanted = [];
    private int _framesPerSecond;
    private ICaptureProcess? _process;
    private bool _hasProcessEnded;
    private bool _isRestartDue;
    private bool _isMonitorReadAsked;
    private bool _isUpdateAsked;
    private bool _isUpdating;
    private bool _isDisposed;

    public CaptureProcessFrameSource(
        ICaptureProcessStarter starter,
        IMonitorEvents monitorEvents,
        Func<IReadOnlyList<ScreenMonitor>?> readMonitors,
        TimeProvider? timeProvider = null)
    {
        _starter = starter;
        _monitorEvents = monitorEvents;
        _readMonitors = readMonitors;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _log = new CaptureProcessLog(_timeProvider);
        _restartTimer = _timeProvider.CreateTimer(_ => OnRestartDue(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _monitorTimer = _timeProvider.CreateTimer(_ => ReadMonitorsAgain(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _monitorEvents.Changed += OnMonitorsChanged;
    }

    public event Action? MonitorsChanged;

    public IReadOnlyList<ScreenMonitor> Monitors
    {
        get
        {
            lock (_lock)
            {
                return _monitors ??= _readMonitors() ?? [];
            }
        }
    }

    public void Follow(IReadOnlyCollection<string> monitorIds, int framesPerSecond)
    {
        lock (_lock)
        {
            if (_framesPerSecond == framesPerSecond && _wanted.SetEquals(monitorIds))
            {
                return;
            }

            _framesPerSecond = framesPerSecond;
            _wanted = [.. monitorIds];
        }

        QueueUpdate();
    }

    public ScreenFrameStatus Read(string monitorId, ScreenFrame frame)
    {
        lock (_lock)
        {
            if (_monitors is null)
            {
                return ScreenFrameStatus.Waiting;
            }

            if (FindMonitorLocked(monitorId) is not { } monitor)
            {
                return ScreenFrameStatus.MonitorMissing;
            }

            if (FindSlotLocked(monitor.Id) is not { IsFollowed: true, HasFrame: true } slot)
            {
                return ScreenFrameStatus.Waiting;
            }

            if (frame.Width == 0 || frame.Timestamp != slot.Latest.Timestamp)
            {
                slot.Latest.CopyTo(frame);
            }

            return ScreenFrameStatus.Ready;
        }
    }

    public void Dispose()
    {
        _monitorEvents.Changed -= OnMonitorsChanged;
        lock (_lock)
        {
            _isDisposed = true;
        }

        _restartTimer.Dispose();
        _monitorTimer.Dispose();
        lock (_processLock)
        {
            StopProcess();
        }
    }

    private void OnMonitorsChanged()
    {
        ReadMonitorsAgain();

        // Windows can say it before a monitor that comes back has its name and place.
        ScheduleMonitorRead(SettleDelay);
    }

    private void ReadMonitorsAgain()
    {
        lock (_lock)
        {
            _isMonitorReadAsked = true;
        }

        QueueUpdate();
    }

    private void OnRestartDue()
    {
        lock (_lock)
        {
            _isRestartDue = true;
        }

        QueueUpdate();
    }

    private void QueueUpdate()
    {
        lock (_lock)
        {
            _isUpdateAsked = true;
            if (_isUpdating || _isDisposed)
            {
                return;
            }

            _isUpdating = true;
        }

        ThreadPool.UnsafeQueueUserWorkItem(static source => source.RunUpdates(), this, preferLocal: false);
    }

    private void RunUpdates()
    {
        while (TakeUpdate())
        {
            UpdateMonitors();
            lock (_processLock)
            {
                UpdateProcess();
            }
        }
    }

    private bool TakeUpdate()
    {
        lock (_lock)
        {
            _isUpdating = _isUpdateAsked && !_isDisposed;
            _isUpdateAsked = false;
            return _isUpdating;
        }
    }

    private void UpdateMonitors()
    {
        lock (_lock)
        {
            if (_monitors is not null && !_isMonitorReadAsked)
            {
                return;
            }

            _isMonitorReadAsked = false;
        }

        var monitors = _readMonitors();
        bool hasChanged;
        lock (_lock)
        {
            var known = _monitors;
            _monitors = monitors ?? known ?? [];
            hasChanged = known is not null && !known.SequenceEqual(_monitors);
        }

        if (hasChanged)
        {
            MonitorsChanged?.Invoke();
        }
    }

    private void UpdateProcess()
    {
        var line = CreateCommand(out var isMonitorMissing);
        if (isMonitorMissing)
        {
            ScheduleMonitorRead(MissingMonitorDelay);
        }

        if (line is null)
        {
            StopProcess();
            _restartDelay = TimeSpan.Zero;
            _isWaitingToRestart = false;
            return;
        }

        if (HasProcessEnded())
        {
            StopProcess();
            WaitToRestart(wasHealthy: _timeProvider.GetElapsedTime(_startedAt) >= HealthyPeriod);
        }

        if (_isWaitingToRestart && !TakeRestart())
        {
            return;
        }

        _isWaitingToRestart = false;
        if (_sentLine is null && !StartProcess())
        {
            WaitToRestart(wasHealthy: false);
            return;
        }

        if (line != _sentLine)
        {
            Send(line);
        }
    }

    // The monitors to capture now, or null for none.
    private string? CreateCommand(out bool isMonitorMissing)
    {
        lock (_lock)
        {
            isMonitorMissing = false;
            var followed = new HashSet<FollowedMonitor>();
            foreach (var monitorId in _isDisposed ? [] : _wanted)
            {
                var monitor = FindMonitorLocked(monitorId);
                isMonitorMissing |= monitor is null;
                if (monitor is not null && GetSlotLocked(monitor.Id) is { } slot)
                {
                    followed.Add(slot);
                }
            }

            var monitors = new Dictionary<byte, string>();
            for (var index = 0; index < _slots.Count; index++)
            {
                var slot = _slots[index];
                slot.IsFollowed = followed.Contains(slot);
                slot.HasFrame &= slot.IsFollowed;
                if (slot.IsFollowed)
                {
                    monitors.Add((byte)index, slot.MonitorId);
                }
            }

            return monitors.Count == 0 ? null : new FollowCommand(_framesPerSecond, monitors).ToLine();
        }
    }

    private bool StartProcess()
    {
        var process = _starter.Start();
        if (process is null)
        {
            return false;
        }

        _startedAt = _timeProvider.GetTimestamp();
        _sentLine = string.Empty;
        lock (_lock)
        {
            _process = process;
            _hasProcessEnded = false;
        }

        new Thread(() => ReadFrames(process)) { IsBackground = true, Name = "Screen frames" }.Start();
        return true;
    }

    private void Send(string line)
    {
        ICaptureProcess? process;
        lock (_lock)
        {
            process = _process;
        }

        try
        {
            process?.Send(line);
            _sentLine = line;
        }
        catch (IOException exception)
        {
            // The thread that reads the images sees the end as well, and asks for a restart.
            _log.Warning($"The capture process could not be told what to capture: {exception.Message}");
            return;
        }

        _log.Information($"The capture process follows {DescribeFollowedMonitors()}.");
    }

    private string DescribeFollowedMonitors()
    {
        lock (_lock)
        {
            var monitors = _slots
                .Select((slot, number) => (slot, number))
                .Where(entry => entry.slot.IsFollowed)
                .Select(entry => $"monitor {entry.number} ({FindMonitorLocked(entry.slot.MonitorId)?.Name})");
            return $"{string.Join(", ", monitors)} at {_framesPerSecond} images per second";
        }
    }

    private void StopProcess()
    {
        ICaptureProcess? process;
        lock (_lock)
        {
            process = _process;
            _process = null;
            _hasProcessEnded = false;
        }

        _sentLine = null;
        process?.Dispose();
    }

    private void WaitToRestart(bool wasHealthy)
    {
        _restartDelay = wasHealthy || _restartDelay == TimeSpan.Zero ? FirstRestartDelay : _restartDelay * 2;
        _restartDelay = _restartDelay < MaximumRestartDelay ? _restartDelay : MaximumRestartDelay;
        _isWaitingToRestart = true;
        lock (_lock)
        {
            _isRestartDue = false;
        }

        _restartTimer.Change(_restartDelay, Timeout.InfiniteTimeSpan);
        _log.Warning($"The capture process is not running; it starts again in {_restartDelay.TotalSeconds:0} s.");
    }

    private bool HasProcessEnded()
    {
        lock (_lock)
        {
            return _hasProcessEnded;
        }
    }

    private bool TakeRestart()
    {
        lock (_lock)
        {
            var isDue = _isRestartDue;
            _isRestartDue = false;
            return isDue;
        }
    }

    private void ScheduleMonitorRead(TimeSpan delay) => _monitorTimer.Change(delay, Timeout.InfiniteTimeSpan);

    private void ReadFrames(ICaptureProcess process)
    {
        try
        {
            var frames = process.Frames;
            var buffer = new byte[FrameMessage.MaximumLength];
            var headerBytes = buffer.AsSpan(0, FrameHeader.Length);
            while (true)
            {
                frames.ReadExactly(headerBytes);
                if (!FrameHeader.TryRead(headerBytes, out var header))
                {
                    throw new InvalidDataException("The capture process sent something that is not an image.");
                }

                var pixels = buffer.AsSpan(FrameHeader.Length, header.PixelBytes);
                frames.ReadExactly(pixels);
                Store(process, header, pixels);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ObjectDisposedException or InvalidOperationException)
        {
            OnProcessEnded(process, exception);
        }
    }

    private void Store(ICaptureProcess process, FrameHeader header, ReadOnlySpan<byte> pixels)
    {
        lock (_lock)
        {
            if (_process != process || header.Slot >= _slots.Count || !_slots[header.Slot].IsFollowed)
            {
                return;
            }

            var slot = _slots[header.Slot];
            FrameMessage.ReadPixels(header, pixels, slot.Latest);
            slot.HasFrame = true;
        }
    }

    private void OnProcessEnded(ICaptureProcess process, Exception exception)
    {
        lock (_lock)
        {
            // Stopped on purpose.
            if (_process != process)
            {
                return;
            }

            _hasProcessEnded = true;
        }

        _log.Warning($"The capture process ended: {exception.Message}");
        QueueUpdate();
    }

    private ScreenMonitor? FindMonitorLocked(string monitorId)
    {
        foreach (var monitor in _monitors ?? [])
        {
            var isMatch = monitorId == ScreenMonitor.MainId
                ? monitor.IsMain
                : string.Equals(monitor.Id, monitorId, StringComparison.OrdinalIgnoreCase);
            if (isMatch)
            {
                return monitor;
            }
        }

        return null;
    }

    private FollowedMonitor? FindSlotLocked(string monitorId)
    {
        foreach (var slot in _slots)
        {
            if (string.Equals(slot.MonitorId, monitorId, StringComparison.OrdinalIgnoreCase))
            {
                return slot;
            }
        }

        return null;
    }

    private FollowedMonitor? GetSlotLocked(string monitorId)
    {
        var slot = FindSlotLocked(monitorId);
        if (slot is null && _slots.Count < MaximumSlots)
        {
            slot = new FollowedMonitor(monitorId);
            _slots.Add(slot);
        }

        return slot;
    }

    private sealed class FollowedMonitor(string monitorId)
    {
        public string MonitorId { get; } = monitorId;

        public ScreenFrame Latest { get; } = new();

        public bool IsFollowed { get; set; }

        public bool HasFrame { get; set; }
    }
}
