using BuurmansRgb.Core;
using Microsoft.Extensions.Time.Testing;

namespace BuurmansRgb.Providers.Wled.Tests;

public sealed class WledDeviceProviderTests : IDisposable
{
    private const string DeviceId = "wled:a842e3010203";

    private static readonly TimeSpan OneMillisecond = TimeSpan.FromMilliseconds(1);

    private readonly FakeTimeProvider _time = new();
    private readonly FakeWled _wled = FakeWled.Start();
    private readonly WledDeviceProvider _provider;

    public WledDeviceProviderTests()
    {
        _provider = TestWledProviders.Create(_time);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _wled.Dispose();
    }

    [Fact]
    public async Task DiscoverAsync_WhenAWledAnswers_ListsItAsAStrip()
    {
        var devices = await StartAsync(_wled.Host);

        var device = Assert.Single(devices);
        Assert.Equal(DeviceId, device.Id);
        Assert.Equal("WLED-Bureau", device.Name);
        Assert.Equal(DeviceType.LedStrip, device.Type);
        Assert.Equal(DeviceSource.Hardware, device.Source);
        Assert.True(device.IsWled);
        Assert.Equal(120, Assert.Single(device.Zones).LedCount);
    }

    [Fact]
    public async Task DiscoverAsync_WhenAWledDoesNotAnswer_ListsItOnlyInTheStatuses()
    {
        _wled.IsReachable = false;

        var devices = await StartAsync(_wled.Host);

        Assert.Empty(devices);
        var status = Assert.Single(_provider.Statuses);
        Assert.Equal(_wled.Host, status.Host);
        Assert.False(status.IsReachable);
    }

    [Fact]
    public async Task DiscoverAsync_WhenOneWledIsAddedAtTwoAddresses_ListsItOnce()
    {
        var devices = await StartAsync(_wled.Host, _wled.Host.Replace("127.0.0.1", "localhost", StringComparison.Ordinal));

        Assert.Single(devices);
        Assert.Single(_provider.Statuses);
        Assert.Equal(_wled.Host, Assert.Single(_provider.Entries).Host);
    }

    [Fact]
    public void Load_WhenAnAddressIsNotValid_LeavesItOut()
    {
        _provider.Load([new WledEntry("not an address", null, null, 0), new WledEntry(_wled.Host, null, null, 0)]);

        Assert.Equal(_wled.Host, Assert.Single(_provider.Entries).Host);
    }

    [Fact]
    public async Task Load_WhenTheSameWledsAreLoadedAgain_AsksNothing()
    {
        await StartAsync(_wled.Host);

        _provider.Load(_provider.Entries);
        await _provider.WhenIdleAsync();

        Assert.Single(_wled.Requests);
    }

    [Fact]
    public async Task SetLeds_WhenSendingAFrame_SendsItAsDnrgb()
    {
        await StartAsync(_wled.Host);

        _provider.SetLeds(DeviceId, Enumerable.Repeat(Red, 120).ToArray());

        var packet = await NextPacketAsync();
        Assert.Equal([WledPacket.Protocol, WledPacket.TimeoutSeconds, 0, 0, 255, 0, 0], packet[..7]);
        Assert.Equal(WledPacket.LengthFor(120), packet.Length);
    }

    [Fact]
    public async Task SetLeds_WhenTheStripHasMoreThan489Leds_SendsAPacketPerPartWithItsStartIndex()
    {
        _wled.LedCount = 600;
        await StartAsync(_wled.Host);

        _provider.SetLeds(DeviceId, Enumerable.Repeat(Blue, 600).ToArray());

        await Eventually.TrueAsync(() => _wled.Packets.Count == 2);
        Assert.Equal([0, 489], _wled.Packets.Select(packet => (packet[2] << 8) | packet[3]).Order());
    }

    [Fact]
    public async Task SetLeds_WhenTheLedCountDoesNotMatch_SendsNothing()
    {
        await StartAsync(_wled.Host);

        _provider.SetLeds(DeviceId, Enumerable.Repeat(Red, 60).ToArray());
        _provider.SetLeds("wled:000000000000", Enumerable.Repeat(Red, 120).ToArray());
        _provider.SetLeds(DeviceId, Enumerable.Repeat(Blue, 120).ToArray());

        var packet = await NextPacketAsync();
        Assert.Equal([0, 0, 255], packet[4..7]);
    }

    [Fact]
    public async Task SetLeds_WhenSendingAFrame_AllocatesNothing()
    {
        await StartAsync(_wled.Host);
        var colors = Enumerable.Repeat(Orange, 120).ToArray();
        _provider.SetLeds(DeviceId, colors);

        var allocated = Allocations.During(() =>
        {
            for (var index = 0; index < 100; index++)
            {
                _provider.SetLeds(DeviceId, colors);
            }
        });

        Assert.Equal(0, allocated);
    }

    [Fact]
    public async Task KeepAlive_WhenASecondPasses_SendsTheLastFrameAgain()
    {
        await StartAsync(_wled.Host);
        _provider.SetLeds(DeviceId, Enumerable.Repeat(Green, 120).ToArray());
        var sent = await NextPacketAsync();

        _time.Advance(WledDeviceProvider.KeepAliveInterval);

        Assert.Equal(sent, await NextPacketAsync());
    }

    [Fact]
    public async Task KeepAlive_WhenTheFrameIsBlack_KeepsSendingBlack()
    {
        await StartAsync(_wled.Host);
        _provider.SetLeds(DeviceId, Enumerable.Repeat(Red, 120).ToArray());
        _provider.SetLeds(DeviceId, new RgbColor[120]);
        await Eventually.TrueAsync(() => _wled.Packets.Count == 2);
        _wled.ClearPackets();

        for (var second = 0; second < 3; second++)
        {
            _time.Advance(WledDeviceProvider.KeepAliveInterval);
        }

        await Eventually.TrueAsync(() => _wled.Packets.Count == 3);
        Assert.All(_wled.Packets, packet => Assert.All(packet[WledPacket.HeaderLength..], value => Assert.Equal(0, value)));
    }

    [Fact]
    public async Task Dispose_WhenAFrameWasSent_SendsNothingMore()
    {
        await StartAsync(_wled.Host);
        _provider.SetLeds(DeviceId, Enumerable.Repeat(Red, 120).ToArray());
        await NextPacketAsync();

        _provider.Dispose();
        _time.Advance(TimeSpan.FromSeconds(5));
        _provider.SetLeds(DeviceId, Enumerable.Repeat(Red, 120).ToArray());

        await Task.Delay(200, Ct);
        Assert.Empty(_wled.Packets);
    }

    [Fact]
    public async Task Poll_WhenAWledStopsAnswering_DropsItAndShowsItAsNotReachable()
    {
        await StartAsync(_wled.Host);
        var devicesChanged = 0;
        _provider.DevicesChanged += (_, _) => devicesChanged++;
        _wled.IsReachable = false;

        await PollAsync(WledDeviceProvider.PollInterval);

        Assert.Empty(await _provider.DiscoverAsync(Ct));
        Assert.False(Assert.Single(_provider.Statuses).IsReachable);
        Assert.Equal(1, devicesChanged);
    }

    [Fact]
    public async Task Poll_WhenAWledAnswersAgain_ListsItAgain()
    {
        _wled.IsReachable = false;
        await StartAsync(_wled.Host);
        _wled.IsReachable = true;

        await PollAsync(WledDeviceProvider.UnreachablePollInterval);

        Assert.Single(await _provider.DiscoverAsync(Ct));
        Assert.True(Assert.Single(_provider.Statuses).IsReachable);
    }

    [Fact]
    public async Task Poll_WhenAWledDoesNotAnswerInTime_ShowsItAsNotReachableAndKeepsPolling()
    {
        using var provider = TestWledProviders.Create(_time, requestTimeout: TimeSpan.FromSeconds(1));
        provider.Load([new WledEntry(_wled.Host, null, null, 0)]);
        await provider.DiscoverAsync(Ct);
        await provider.WhenIdleAsync();
        _wled.IsHanging = true;

        _time.Advance(WledDeviceProvider.PollInterval);
        await provider.WhenIdleAsync();
        var reachableWhileHanging = Assert.Single(provider.Statuses).IsReachable;
        _wled.IsHanging = false;
        _time.Advance(WledDeviceProvider.UnreachablePollInterval);
        await provider.WhenIdleAsync();

        Assert.False(reachableWhileHanging);
        Assert.True(Assert.Single(provider.Statuses).IsReachable);
    }

    [Fact]
    public async Task Poll_WhenAnotherWledDoesNotAnswer_ListsTheOneThatAnswersWithoutWaiting()
    {
        using var hanging = FakeWled.Start("WLED-Kast", "a8:42:e3:0a:0b:0c", 60);
        hanging.IsHanging = true;
        using var provider = TestWledProviders.Create(_time, requestTimeout: TimeSpan.FromMinutes(1));
        provider.Load([new WledEntry(hanging.Host, null, null, 0), new WledEntry(_wled.Host, null, null, 0)]);

        await provider.DiscoverAsync(Ct);

        await Eventually.TrueAsync(() => provider.Statuses.Any(status => status.Host == _wled.Host && status.IsReachable));
    }

    [Fact]
    public async Task Poll_WhenTheLedCountAndNameChange_UpdatesTheDeviceAndTheEntry()
    {
        await StartAsync(_wled.Host);
        var entriesChanged = 0;
        _provider.EntriesChanged += (_, _) => entriesChanged++;
        _wled.LedCount = 60;
        _wled.Name = "WLED-Kast";

        await PollAsync(WledDeviceProvider.PollInterval);

        var device = Assert.Single(await _provider.DiscoverAsync(Ct));
        Assert.Equal(60, device.LedCount);
        Assert.Equal("WLED-Kast", device.Name);
        Assert.Equal(new WledEntry(_wled.Host, DeviceId, "WLED-Kast", 60), Assert.Single(_provider.Entries));
        Assert.Equal(1, entriesChanged);
    }

    [Fact]
    public async Task Poll_WhenPolling_OnlyAsksForTheInfo()
    {
        await StartAsync(_wled.Host);
        _provider.SetLeds(DeviceId, Enumerable.Repeat(Red, 120).ToArray());

        await PollAsync(WledDeviceProvider.PollInterval);

        Assert.All(_wled.Requests, request => Assert.Equal("GET /json/info", request));
    }

    [Fact]
    public async Task Poll_WhenAWledAnswers_AsksItAgainAfterThePollInterval()
    {
        await StartAsync(_wled.Host);

        await PollAsync(WledDeviceProvider.PollInterval - OneMillisecond);
        var requestsBefore = _wled.Requests.Count;
        await PollAsync(OneMillisecond);

        Assert.Equal(TimeSpan.FromMinutes(2), WledDeviceProvider.PollInterval);
        Assert.Equal(1, requestsBefore);
        Assert.Equal(2, _wled.Requests.Count);
    }

    [Fact]
    public async Task Poll_WhenAWledStaysGone_KeepsAskingItEveryUnreachablePollInterval()
    {
        _wled.IsReachable = false;
        await StartAsync(_wled.Host);
        await PollAsync(WledDeviceProvider.UnreachablePollInterval);
        await PollAsync(WledDeviceProvider.UnreachablePollInterval);
        _wled.IsReachable = true;

        await PollAsync(WledDeviceProvider.UnreachablePollInterval);

        Assert.Equal(TimeSpan.FromSeconds(30), WledDeviceProvider.UnreachablePollInterval);
        Assert.True(Assert.Single(_provider.Statuses).IsReachable);
    }

    [Fact]
    public async Task Poll_WhenAWledStoppedAnswering_AsksItAgainAfterTheUnreachablePollInterval()
    {
        await StartAsync(_wled.Host);
        _wled.IsReachable = false;
        await PollAsync(WledDeviceProvider.PollInterval);
        _wled.IsReachable = true;

        await PollAsync(WledDeviceProvider.UnreachablePollInterval - OneMillisecond);
        var reachableBefore = Assert.Single(_provider.Statuses).IsReachable;
        await PollAsync(OneMillisecond);

        Assert.False(reachableBefore);
        Assert.True(Assert.Single(_provider.Statuses).IsReachable);
    }

    [Fact]
    public async Task Poll_WhenAWledAnsweredAgain_AsksItAgainAfterThePollInterval()
    {
        _wled.IsReachable = false;
        await StartAsync(_wled.Host);
        _wled.IsReachable = true;
        await PollAsync(WledDeviceProvider.UnreachablePollInterval);

        await PollAsync(WledDeviceProvider.PollInterval - OneMillisecond);
        var requestsBefore = _wled.Requests.Count;
        await PollAsync(OneMillisecond);

        Assert.Equal(1, requestsBefore);
        Assert.Equal(2, _wled.Requests.Count);
    }

    [Fact]
    public async Task Poll_WhenAnotherWledIsGone_AsksTheOneThatAnswersNoMoreOften()
    {
        using var gone = FakeWled.Start("WLED-Kast", "a8:42:e3:0a:0b:0c", 60);
        gone.IsReachable = false;
        await StartAsync(gone.Host, _wled.Host);

        await PollAsync(WledDeviceProvider.UnreachablePollInterval);
        await PollAsync(WledDeviceProvider.UnreachablePollInterval);
        gone.IsReachable = true;
        await PollAsync(WledDeviceProvider.UnreachablePollInterval);
        var requestsBefore = _wled.Requests.Count;
        await PollAsync(WledDeviceProvider.UnreachablePollInterval);

        Assert.All(_provider.Statuses, status => Assert.True(status.IsReachable));
        Assert.Single(gone.Requests);
        Assert.Equal(1, requestsBefore);
        Assert.Equal(2, _wled.Requests.Count);
    }

    [Fact]
    public async Task AddAsync_WhenAnotherWledIsGone_DoesNotPostponeAskingThatOne()
    {
        using var gone = FakeWled.Start("WLED-Kast", "a8:42:e3:0a:0b:0c", 60);
        gone.IsReachable = false;
        await StartAsync(gone.Host);
        await PollAsync(WledDeviceProvider.UnreachablePollInterval - TimeSpan.FromSeconds(10));
        gone.IsReachable = true;

        await _provider.AddAsync(_wled.Host, Ct);
        await PollAsync(TimeSpan.FromSeconds(10));

        Assert.All(_provider.Statuses, status => Assert.True(status.IsReachable));
        Assert.Single(_wled.Requests);
    }

    [Fact]
    public async Task RequestRescanAsync_WhenAWledAnswersAgain_ListsItAtOnce()
    {
        _wled.IsReachable = false;
        await StartAsync(_wled.Host);
        _wled.IsReachable = true;

        var outcome = await _provider.RequestRescanAsync(Ct);

        Assert.Equal(RescanOutcome.Rescanned, outcome);
        Assert.Single(await _provider.DiscoverAsync(Ct));
    }

    [Fact]
    public async Task RestoreDevices_WhenTheLedCountChanged_UpdatesTheDeviceAfterTheUnreachablePollInterval()
    {
        await StartAsync(_wled.Host);
        _wled.LedCount = 60;

        _provider.RestoreDevices();
        await _provider.WhenIdleAsync();
        var requestsBefore = _wled.Requests.Count;
        await PollAsync(WledDeviceProvider.UnreachablePollInterval);

        Assert.Equal(1, requestsBefore);
        Assert.Equal(60, Assert.Single(await _provider.DiscoverAsync(Ct)).LedCount);
    }

    [Fact]
    public async Task RestoreDevices_WhenCalledAgain_DoesNotPostponeTheQuestion()
    {
        await StartAsync(_wled.Host);
        _provider.RestoreDevices();
        await PollAsync(TimeSpan.FromSeconds(8));

        _provider.RestoreDevices();
        await PollAsync(WledDeviceProvider.UnreachablePollInterval - TimeSpan.FromSeconds(8));

        Assert.Equal(2, _wled.Requests.Count);
    }

    [Fact]
    public async Task RestoreDevices_WhenTheQuestionWasDueDuringSleep_DoesNotAskAtOnce()
    {
        var time = new SleepingTimeProvider();
        using var provider = TestWledProviders.Create(time);
        provider.Load([new WledEntry(_wled.Host, null, null, 0)]);
        await provider.DiscoverAsync(Ct);
        await provider.WhenIdleAsync();
        time.Sleep(TimeSpan.FromHours(8));

        provider.RestoreDevices();
        time.Advance(WledDeviceProvider.UnreachablePollInterval - OneMillisecond);
        await provider.WhenIdleAsync();
        var requestsBefore = _wled.Requests.Count;
        time.Advance(OneMillisecond);
        await provider.WhenIdleAsync();

        Assert.Equal(1, requestsBefore);
        Assert.Equal(2, _wled.Requests.Count);
    }

    [Fact]
    public async Task RestoreDevices_WhenNotStarted_AsksNothing()
    {
        _provider.Load([new WledEntry(_wled.Host, null, null, 0)]);

        _provider.RestoreDevices();
        await PollAsync(WledDeviceProvider.UnreachablePollInterval);

        Assert.Empty(_wled.Requests);
    }

    [Fact]
    public async Task TryAsync_WhenAWledAnswers_FindsItWithoutAddingIt()
    {
        var check = await _provider.TryAsync(_wled.Host, Ct);

        Assert.Equal(new WledCheck(WledCheckOutcome.Found, "WLED-Bureau", 120), check);
        Assert.Empty(_provider.Entries);
    }

    [Fact]
    public async Task AddAsync_WhenAWledAnswers_AddsIt()
    {
        await StartAsync();
        var devicesChanged = 0;
        _provider.DevicesChanged += (_, _) => devicesChanged++;

        var check = await _provider.AddAsync($"http://{_wled.Host}/", Ct);

        Assert.Equal(new WledCheck(WledCheckOutcome.Added, "WLED-Bureau", 120), check);
        Assert.Equal(new WledEntry(_wled.Host, DeviceId, "WLED-Bureau", 120), Assert.Single(_provider.Entries));
        Assert.Single(await _provider.DiscoverAsync(Ct));
        Assert.Equal(1, devicesChanged);
    }

    [Fact]
    public async Task AddAsync_WhenAWledAnswers_RaisesEntriesChanged()
    {
        await StartAsync();
        var entriesChanged = 0;
        _provider.EntriesChanged += (_, _) => entriesChanged++;

        await _provider.AddAsync(_wled.Host, Ct);

        Assert.Equal(1, entriesChanged);
    }

    [Fact]
    public async Task AddAsync_WhenTheSameWledIsAddedAtAnotherAddress_KeepsOneAtTheNewAddress()
    {
        await StartAsync(_wled.Host);
        var otherAddress = _wled.Host.Replace("127.0.0.1", "localhost", StringComparison.Ordinal);

        var check = await _provider.AddAsync(otherAddress, Ct);

        Assert.Equal(WledCheckOutcome.AlreadyAdded, check.Outcome);
        Assert.Equal(otherAddress, Assert.Single(_provider.Entries).Host);
        Assert.Single(await _provider.DiscoverAsync(Ct));
    }

    [Fact]
    public async Task AddAsync_WhenTheAddressIsNotValid_ReturnsInvalidAddress()
    {
        var check = await _provider.AddAsync("http://", Ct);

        Assert.Equal(WledCheckOutcome.InvalidAddress, check.Outcome);
        Assert.Empty(_provider.Entries);
    }

    [Fact]
    public async Task AddAsync_WhenNothingAnswers_ReturnsUnreachableAndAddsNothing()
    {
        _wled.IsReachable = false;

        var check = await _provider.AddAsync(_wled.Host, Ct);

        Assert.Equal(WledCheckOutcome.Unreachable, check.Outcome);
        Assert.Empty(_provider.Entries);
    }

    [Fact]
    public async Task AddAsync_WhenTheAnswerIsNotFromAWled_ReturnsNotWled()
    {
        _wled.IsWled = false;

        var check = await _provider.AddAsync(_wled.Host, Ct);

        Assert.Equal(WledCheckOutcome.NotWled, check.Outcome);
        Assert.Empty(_provider.Entries);
    }

    [Fact]
    public async Task Remove_WhenRemovingById_DropsItAndStopsItsKeepAlive()
    {
        await StartAsync(_wled.Host);
        _provider.SetLeds(DeviceId, Enumerable.Repeat(Red, 120).ToArray());
        await NextPacketAsync();

        var removed = _provider.Remove(DeviceId);
        _time.Advance(TimeSpan.FromSeconds(3));

        Assert.True(removed);
        Assert.Empty(_provider.Entries);
        Assert.Empty(_provider.Statuses);
        Assert.Empty(await _provider.DiscoverAsync(Ct));
        await Task.Delay(200, Ct);
        Assert.Empty(_wled.Packets);
    }

    [Fact]
    public async Task Remove_WhenRemovingByAddress_RaisesEntriesChanged()
    {
        await StartAsync(_wled.Host);
        var entriesChanged = 0;
        _provider.EntriesChanged += (_, _) => entriesChanged++;

        _provider.Remove(_wled.Host);

        Assert.Equal(1, entriesChanged);
    }

    [Fact]
    public void Remove_WhenThereIsNoSuchWled_ReturnsFalse()
    {
        Assert.False(_provider.Remove("wled:000000000000"));
    }

    private async Task<IReadOnlyList<RgbDevice>> StartAsync(params string[] hosts)
    {
        _provider.Load([.. hosts.Select(host => new WledEntry(host, null, null, 0))]);
        await _provider.DiscoverAsync(Ct);
        await _provider.WhenIdleAsync();
        return await _provider.DiscoverAsync(Ct);
    }

    private async Task PollAsync(TimeSpan interval)
    {
        _time.Advance(interval);
        await _provider.WhenIdleAsync();
    }

    private async Task<byte[]> NextPacketAsync()
    {
        await Eventually.TrueAsync(() => _wled.Packets.Count > 0);
        var packet = _wled.Packets[0];
        _wled.ClearPackets();
        return packet;
    }

    private sealed class SleepingTimeProvider : FakeTimeProvider
    {
        private long _slept;

        public override long GetTimestamp() => base.GetTimestamp() + _slept;

        public void Sleep(TimeSpan duration) => _slept += (long)(duration.TotalSeconds * TimestampFrequency);
    }
}
