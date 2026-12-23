using System.Net;

namespace BuurmansRgb.Providers.Wled;

// What asking an address for /json/info came to: Found with the info and where its colors go, or
// why not.
internal sealed record WledReply(WledCheckOutcome Outcome, WledInfo? Info = null, IPEndPoint? EndPoint = null)
{
    public static WledReply Unreachable { get; } = new(WledCheckOutcome.Unreachable);

    public static WledReply NotWled { get; } = new(WledCheckOutcome.NotWled);

    public bool IsFound => Info is not null && EndPoint is not null;
}
