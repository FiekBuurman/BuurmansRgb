using System.Diagnostics;
using System.Net;
using BuurmansRgb.Core;

namespace BuurmansRgb.Providers.Wled;

// The WLEDs the user added by address. Each is a device while it answers /json/info, which the
// provider asks every PollInterval; one that does not answer is only in Statuses and is asked every
// UnreachablePollInterval, without asking the others more often. After sleep each is asked within
// UnreachablePollInterval, not at once: the network may not be back yet. The colors go as DNRGB
// packets over UDP. WLED drops them after WledPacket.TimeoutSeconds and goes back to its own
// effect, so the last frame goes again every KeepAliveInterval while the engine runs, black too.
// After Dispose nothing goes out, so WLED shows its own effect again when the engine stops.
public sealed class WledDeviceProvider : IRescannableDeviceProvider, IRestorableDeviceProvider, IDisposable
{
    public static TimeSpan PollInterval { get; } = TimeSpan.FromMinutes(2);

    public static TimeSpan UnreachablePollInterval { get; } = TimeSpan.FromSeconds(30);

    public static TimeSpan KeepAliveInterval { get; } = TimeSpan.FromSeconds(1);

    public static TimeSpan RequestTimeout { get; } = TimeSpan.FromSeconds(5);

    private const string ZoneName = "Strip";

    private static readonly TimeSpan PollSlack = TimeSpan.FromSeconds(1);

    private readonly TimeProvider _timeProvider;
    private readonly long _createdAt;
    private readonly UdpWledSender _sender = new();
    private readonly WledClient _client;
    private readonly ITimer _pollTimer;
    private readonly ITimer _keepAliveTimer;
    private readonly Lock _gate = new();

    // Not disposed: queued work may still read its token after Dispose.
    private readonly CancellationTokenSource _disposing = new();

    // Polls run one after the other on the thread pool, in order.
    private Task _work = Task.CompletedTask;
    private List<WledEntry> _entries = [];
    private Dictionary<string, WledReply> _replies = new(StringComparer.Ordinal);
    private Dictionary<string, TimeSpan> _nextPolls = new(StringComparer.Ordinal);
    private Dictionary<string, Target> _targets = new(StringComparer.Ordinal);
    private IReadOnlyList<RgbDevice> _devices = [];
    private IReadOnlyList<WledStatus> _statuses = [];
    private bool _keepingAlive;
    private bool _started;
    private bool _disposed;

    internal WledDeviceProvider(TimeProvider timeProvider, TimeSpan? requestTimeout = null)
    {
        _timeProvider = timeProvider;
        _createdAt = timeProvider.GetTimestamp();
        _client = new WledClient(requestTimeout ?? RequestTimeout);
        _pollTimer = timeProvider.CreateTimer(_ => Enqueue(PollDueAsync), state: null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _keepAliveTimer = timeProvider.CreateTimer(_ => KeepAlive(), state: null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public static WledDeviceProvider Create() => new(TimeProvider.System);

    public string Name => "WLED";

    private TimeSpan Now => _timeProvider.GetElapsedTime(_createdAt);

    public event EventHandler? DevicesChanged;

    // The WLEDs, reachable or not, in the order they were added. Raised on any thread.
    public event EventHandler? StatusesChanged;

    // What settings.json keeps changed, such as a WLED that was added or got another name.
    public event EventHandler? EntriesChanged;

    public IReadOnlyList<WledEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                return [.. _entries];
            }
        }
    }

    public IReadOnlyList<WledStatus> Statuses
    {
        get
        {
            lock (_gate)
            {
                return _statuses;
            }
        }
    }

    // The WLEDs of settings.json. An address that is not valid is left out. Until a poll reached
    // them they are not reachable. The same WLEDs again, as after a change of settings.json by
    // hand, change nothing and ask nothing.
    public void Load(IEnumerable<WledEntry> entries)
    {
        List<WledEntry> loaded = [];
        foreach (var entry in entries)
        {
            if (WledAddress.TryNormalize(entry.Host, out var host) && !loaded.Exists(each => each.Host == host))
            {
                loaded.Add(entry with { Host = host });
            }
        }

        Changes changes;
        bool poll;
        lock (_gate)
        {
            if (_disposed || _entries.SequenceEqual(loaded))
            {
                return;
            }

            _entries = loaded;
            changes = RebuildLocked();
            poll = _started;
        }

        Raise(changes);
        if (poll)
        {
            Enqueue(PollAllAsync);
        }
    }

    public Task<IReadOnlyList<RgbDevice>> DiscoverAsync(CancellationToken ct)
    {
        bool start;
        IReadOnlyList<RgbDevice> devices;
        lock (_gate)
        {
            start = !_started && !_disposed;
            _started = true;
            devices = _devices;
        }

        if (start)
        {
            Enqueue(PollAllAsync);
        }

        return Task.FromResult(devices);
    }

    // The engine calls this with its own lock held: UDP sends without waiting. A WLED that is gone,
    // or whose LED count changed, is skipped until the engine catches up.
    public void SetLeds(string deviceId, ReadOnlySpan<RgbColor> colors)
    {
        lock (_gate)
        {
            if (!_targets.TryGetValue(deviceId, out var target) || colors.Length != target.Frame.LedCount)
            {
                return;
            }

            target.Frame.Write(colors);
            target.HasFrame = true;
            SendLocked(target);
            if (!_keepingAlive)
            {
                _keepingAlive = true;
                _keepAliveTimer.Change(KeepAliveInterval, KeepAliveInterval);
            }
        }
    }

    // Always Rescanned: a WLED that does not answer is in Statuses, not a source that is down.
    public async Task<RescanOutcome> RequestRescanAsync(CancellationToken ct)
    {
        await Enqueue(PollAllAsync).WaitAsync(ct).ConfigureAwait(false);
        return RescanOutcome.Rescanned;
    }

    public void RestoreDevices()
    {
        lock (_gate)
        {
            if (!_started || _disposed)
            {
                return;
            }

            var now = Now;
            var soon = now + UnreachablePollInterval;
            foreach (var entry in _entries)
            {
                var next = NextPollLocked(entry.Host);
                if (next < now || next > soon)
                {
                    _nextPolls[entry.Host] = soon;
                }
            }

            SchedulePollLocked();
        }
    }

    // Asks the address for /json/info without adding it.
    public async Task<WledCheck> TryAsync(string address, CancellationToken ct)
    {
        if (!WledAddress.TryNormalize(address, out var host))
        {
            return new WledCheck(WledCheckOutcome.InvalidAddress);
        }

        var reply = await _client.AskAsync(host, ct).ConfigureAwait(false);
        return reply.Info is { } info && reply.IsFound
            ? new WledCheck(WledCheckOutcome.Found, info.Name, info.LedCount)
            : new WledCheck(reply.Outcome);
    }

    // Adds the address once a WLED answers there. A WLED that was added already, by this address or
    // by another with the same MAC, gives AlreadyAdded; it is reached at this address from then on.
    public async Task<WledCheck> AddAsync(string address, CancellationToken ct)
    {
        if (!WledAddress.TryNormalize(address, out var host))
        {
            return new WledCheck(WledCheckOutcome.InvalidAddress);
        }

        var askedAt = Now;
        var reply = await _client.AskAsync(host, ct).ConfigureAwait(false);
        if (reply.Info is not { } info || !reply.IsFound)
        {
            return new WledCheck(reply.Outcome);
        }

        Changes changes;
        bool added;
        lock (_gate)
        {
            if (_disposed)
            {
                return new WledCheck(WledCheckOutcome.Unreachable);
            }

            List<WledEntry> entries = [.. _entries];
            var known = entries.FindIndex(entry => entry.Host == host || entry.Id == info.DeviceId);
            added = known < 0;
            var entry = new WledEntry(host, info.DeviceId, info.Name, info.LedCount);
            if (added)
            {
                entries.Add(entry);
            }
            else
            {
                entries[known] = entry;
            }

            TakeReplyLocked(host, reply, askedAt);
            changes = RebuildLocked(entries);
            if (_started)
            {
                SchedulePollLocked();
            }
        }

        Raise(changes);
        Trace.TraceInformation($"Added WLED '{info.Name}' at {host} with {info.LedCount} LEDs, version {info.Version}.");
        return new WledCheck(added ? WledCheckOutcome.Added : WledCheckOutcome.AlreadyAdded, info.Name, info.LedCount);
    }

    // Removes the WLED by its id or its address; false when there is none. Its colors stop at once,
    // so it goes back to its own effect.
    public bool Remove(string idOrHost)
    {
        WledAddress.TryNormalize(idOrHost, out var host);
        Changes changes;
        lock (_gate)
        {
            List<WledEntry> entries = [.. _entries];
            if (entries.RemoveAll(entry => entry.Id == idOrHost || entry.Host == idOrHost || entry.Host == host) == 0)
            {
                return false;
            }

            changes = RebuildLocked(entries);
        }

        Raise(changes);
        return true;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _targets = new(StringComparer.Ordinal);
            _devices = [];
        }

        _disposing.Cancel();
        _pollTimer.Dispose();
        _keepAliveTimer.Dispose();
        _sender.Dispose();
        _client.Dispose();
    }

    // Completes when no work is queued any more, including work queued while waiting; tests use
    // it to wait for the background.
    internal async Task WhenIdleAsync()
    {
        while (true)
        {
            Task work;
            lock (_gate)
            {
                work = _work;
            }

            await work.ConfigureAwait(false);
            lock (_gate)
            {
                if (_work == work)
                {
                    return;
                }
            }
        }
    }

    // Returns the task of this job, which ends without an exception, also when the work failed.
    private Task Enqueue(Func<CancellationToken, Task> work)
    {
        lock (_gate)
        {
            // Without ExecuteSynchronously the work never runs on the caller's thread, which may
            // hold the engine's lock.
            _work = _work.ContinueWith(_ => RunAsync(work), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default)
                .Unwrap();
            return _work;
        }
    }

    private async Task RunAsync(Func<CancellationToken, Task> work)
    {
        var ct = _disposing.Token;
        try
        {
            await work(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            Trace.TraceError(exception.ToString());
        }
    }

    private Task PollAllAsync(CancellationToken ct) => PollAsync(onlyDue: false, ct);

    private Task PollDueAsync(CancellationToken ct) => PollAsync(onlyDue: true, ct);

    private async Task PollAsync(bool onlyDue, CancellationToken ct)
    {
        string[] hosts;
        TimeSpan askedAt;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            askedAt = Now;
            hosts = [.. _entries.Select(entry => entry.Host).Where(host => !onlyDue || NextPollLocked(host) <= askedAt + PollSlack)];
            foreach (var host in hosts)
            {
                _nextPolls[host] = askedAt + UnreachablePollInterval;
            }
        }

        try
        {
            await Task.WhenAll(hosts.Select(host => AskAsync(host, askedAt, ct))).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                if (!_disposed)
                {
                    SchedulePollLocked();
                }
            }
        }
    }

    private void SchedulePollLocked()
    {
        if (_entries.Count == 0)
        {
            _pollTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }

        var wait = _entries.Min(entry => NextPollLocked(entry.Host)) - Now;
        _pollTimer.Change(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    private TimeSpan NextPollLocked(string host) => _nextPolls.GetValueOrDefault(host);

    private void TakeReplyLocked(string host, WledReply reply, TimeSpan askedAt)
    {
        _replies[host] = reply;
        _nextPolls[host] = askedAt + (reply.IsFound ? PollInterval : UnreachablePollInterval);
    }

    private async Task AskAsync(string host, TimeSpan askedAt, CancellationToken ct)
    {
        var reply = await _client.AskAsync(host, ct).ConfigureAwait(false);
        Changes changes;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            TakeReplyLocked(host, reply, askedAt);
            changes = RebuildLocked();
        }

        Raise(changes);
    }

    // Works out the entries, statuses and devices from the entries (changed ones when given, so
    // they count as a change) and the last replies. The same MAC at two addresses is one WLED: the
    // first entry stays, at the address where it answers.
    private Changes RebuildLocked(IReadOnlyList<WledEntry>? changed = null)
    {
        List<WledEntry> entries = [];
        foreach (var entry in changed ?? _entries)
        {
            var reply = ReplyFor(entry.Host);
            var updated = reply?.Info is { } info
                ? entry with { Id = info.DeviceId, Name = info.Name, LedCount = info.LedCount }
                : entry;
            var same = updated.Id is null ? -1 : entries.FindIndex(each => each.Id == updated.Id);
            if (same < 0)
            {
                entries.Add(updated);
            }
            else if (ReplyFor(entries[same].Host) is null && reply is not null)
            {
                entries[same] = updated;
            }
        }

        _replies = KeepHosts(_replies, entries);
        _nextPolls = KeepHosts(_nextPolls, entries);

        Dictionary<string, Target> targets = new(StringComparer.Ordinal);
        List<WledStatus> statuses = [];
        foreach (var entry in entries)
        {
            var reply = ReplyFor(entry.Host);
            statuses.Add(new WledStatus(entry.Host, entry.Id, entry.Name ?? entry.Host, entry.LedCount, reply is not null));
            if (reply is not { Info: { } info, EndPoint: { } endPoint })
            {
                continue;
            }

            var device = new RgbDevice(info.DeviceId, info.Name, DeviceType.LedStrip, [RgbZone.Fixed(ZoneName, info.LedCount)])
            {
                Source = DeviceSource.Hardware,
                IsWled = true,
            };
            var address = endPoint.Serialize();
            if (_targets.TryGetValue(info.DeviceId, out var kept) && kept.Frame.LedCount == info.LedCount)
            {
                kept.Device = device;
                kept.Address = address;
                targets[info.DeviceId] = kept;
            }
            else
            {
                targets[info.DeviceId] = new Target(new WledFrame(info.LedCount)) { Device = device, Address = address };
            }
        }

        var changes = new Changes(
            Devices: !SameDevices(_devices, targets.Values),
            Statuses: !_statuses.SequenceEqual(statuses),
            Entries: !_entries.SequenceEqual(entries));
        TraceReachability(statuses);
        _entries = entries;
        _targets = targets;
        _devices = [.. targets.Values.Select(target => target.Device)];
        _statuses = statuses;
        return changes;
    }

    private WledReply? ReplyFor(string host) => _replies.TryGetValue(host, out var reply) && reply.IsFound ? reply : null;

    private static Dictionary<string, T> KeepHosts<T>(Dictionary<string, T> byHost, List<WledEntry> entries) =>
        entries.Select(entry => entry.Host).Where(byHost.ContainsKey)
            .ToDictionary(host => host, host => byHost[host], StringComparer.Ordinal);

    private static bool SameDevices(IReadOnlyList<RgbDevice> devices, IEnumerable<Target> targets) =>
        devices.Select(device => (device.Id, device.Name, device.LedCount))
            .SequenceEqual(targets.Select(target => (target.Device.Id, target.Device.Name, target.Device.LedCount)));

    private void TraceReachability(List<WledStatus> statuses)
    {
        foreach (var status in statuses)
        {
            var before = _statuses.FirstOrDefault(each => each.Host == status.Host);
            if (before is not null && before.IsReachable != status.IsReachable)
            {
                Trace.TraceInformation(status.IsReachable
                    ? $"WLED '{status.Name}' at {status.Host} answers again."
                    : $"WLED '{status.Name}' at {status.Host} does not answer.");
            }
        }
    }

    private void KeepAlive()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            var sent = false;
            foreach (var target in _targets.Values)
            {
                if (target.HasFrame)
                {
                    SendLocked(target);
                    sent = true;
                }
            }

            if (!sent)
            {
                _keepingAlive = false;
                _keepAliveTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            }
        }
    }

    private void SendLocked(Target target)
    {
        for (var index = 0; index < target.Frame.PacketCount; index++)
        {
            _sender.Send(target.Address, target.Frame.Packet(index));
        }
    }

    private void Raise(Changes changes)
    {
        if (changes.Entries)
        {
            EntriesChanged?.Invoke(this, EventArgs.Empty);
        }

        if (changes.Statuses)
        {
            StatusesChanged?.Invoke(this, EventArgs.Empty);
        }

        if (changes.Devices)
        {
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private readonly record struct Changes(bool Devices, bool Statuses, bool Entries);

    private sealed class Target(WledFrame frame)
    {
        public WledFrame Frame { get; } = frame;

        public required RgbDevice Device { get; set; }

        public required SocketAddress Address { get; set; }

        public bool HasFrame { get; set; }
    }
}
