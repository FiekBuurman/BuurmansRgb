using System.Diagnostics;
using System.IO;
using System.Net;
using BuurmansRgb.UI.Services;

namespace BuurmansRgb.UI.Tests;

public sealed class MdnsWledFinderTests
{
    private const string Mac = "a842e3010203";

    private static readonly TimeSpan QueryInterval = TimeSpan.FromMilliseconds(400);
    private static readonly IPAddress NotOnThisPc = IPAddress.Parse("203.0.113.1");
    private static readonly FoundWled Bureau = new("wled-bureau.local", "192.168.1.50", $"wled:{Mac}");

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FindAsync_WhenTwoWledsAnswer_FindsBothOnce()
    {
        using var responder = new FakeMdnsResponder([Answer("wled-bureau", Mac, 50), Answer("wled-kast", null, 51), Answer("wled-bureau", Mac, 50)]);

        var found = await Finder(responder, IPAddress.Loopback).FindAsync(TestToken);

        Assert.Equal([Bureau, new FoundWled("wled-kast.local", "192.168.1.51", null)], found);
        Assert.Equal(3, responder.Questions);
    }

    [Fact]
    public async Task FindAsync_WhenAWledAnswersOnTwoAdapters_FindsItOnce()
    {
        using var responder = new FakeMdnsResponder([Answer("wled-bureau", Mac, 50)]);

        var found = await Finder(responder, IPAddress.Loopback, IPAddress.Loopback).FindAsync(TestToken);

        Assert.Equal([Bureau], found);
    }

    [Fact]
    public async Task FindAsync_WhenAWledTellsMoreInItsSecondAnswer_JoinsThem()
    {
        using var responder = new FakeMdnsResponder([Answer("wled-bureau", Mac, null), Answer("wled-bureau", null, 50)]);

        var found = await Finder(responder, IPAddress.Loopback).FindAsync(TestToken);

        Assert.Equal([Bureau], found);
    }

    [Fact]
    public async Task FindAsync_WhenOnlyTheLastQuestionIsAnswered_StillFindsTheWled()
    {
        using var responder = new FakeMdnsResponder([Answer("wled-bureau", Mac, 50)], firstAnswered: 3);

        var found = await Finder(responder, IPAddress.Loopback).FindAsync(TestToken);

        Assert.Equal([Bureau], found);
    }

    [Fact]
    public async Task FindAsync_WhenBrokenAndTooLongPacketsComeFirst_StillFindsTheWled()
    {
        using var responder = new FakeMdnsResponder([[], [1, 2, 3], new byte[MdnsWledMessage.MaxLength + 1], Answer("wled-bureau", Mac, 50)]);

        var found = await Finder(responder, IPAddress.Loopback).FindAsync(TestToken);

        Assert.Equal([Bureau], found);
    }

    [Fact]
    public async Task FindAsync_WhenVeryManyAnswer_KeepsALimitedNumber()
    {
        var answers = Enumerable.Range(0, MdnsWledFinder.MaxFound + 20).Select(i => Answer($"wled-{i}", null, null)).ToList();
        using var responder = new FakeMdnsResponder(answers);

        var found = await Finder(responder, IPAddress.Loopback).FindAsync(TestToken);

        Assert.Equal(MdnsWledFinder.MaxFound, found.Count);
    }

    [Fact]
    public async Task FindAsync_WhenNothingAnswers_FindsNothing()
    {
        using var responder = new FakeMdnsResponder([]);

        Assert.Empty(await Finder(responder, IPAddress.Loopback).FindAsync(TestToken));
    }

    [Fact]
    public async Task FindAsync_WhenThereIsNoAdapter_Throws()
    {
        using var responder = new FakeMdnsResponder([Answer("wled-bureau", Mac, 50)]);

        await Assert.ThrowsAsync<IOException>(() => Finder(responder).FindAsync(TestToken));
        Assert.Equal(0, responder.Questions);
    }

    [Fact]
    public async Task FindAsync_WhenOneAdapterFails_SearchesOnTheOther()
    {
        using var responder = new FakeMdnsResponder([Answer("wled-bureau", Mac, 50)]);

        var found = await Finder(responder, NotOnThisPc, IPAddress.Loopback).FindAsync(TestToken);

        Assert.Equal([Bureau], found);
    }

    [Fact]
    public async Task FindAsync_WhenEveryAdapterFails_Throws()
    {
        using var responder = new FakeMdnsResponder([]);

        await Assert.ThrowsAsync<IOException>(() => Finder(responder, NotOnThisPc).FindAsync(TestToken));
    }

    [Fact]
    public async Task FindAsync_WhenCancelled_StopsRightAway()
    {
        using var responder = new FakeMdnsResponder([]);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestToken);
        var finder = new MdnsWledFinder(() => [IPAddress.Loopback], responder.EndPoint, TimeSpan.FromMinutes(1));
        var watch = Stopwatch.StartNew();

        var finding = finder.FindAsync(cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => finding);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30));
    }

    private static MdnsWledFinder Finder(FakeMdnsResponder responder, params IPAddress[] adapters) =>
        new(() => adapters, responder.EndPoint, QueryInterval);

    private static byte[] Answer(string name, string? mac, int? lastByte) =>
        MdnsPacket.ForWled(name, $"{name}.local", mac, lastByte is null ? null : $"192.168.1.{lastByte}");
}
