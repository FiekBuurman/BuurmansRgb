namespace BuurmansRgb.Contracts;

// What IEngineApi.TryWledAsync or AddWledAsync came to. A new value goes at the end, so the
// numbers of the others stay the same between versions.
public enum WledProbeOutcome
{
    // A WLED answered at the address (TryWledAsync).
    Found,

    // A WLED answered and is added (AddWledAsync).
    Added,

    // That WLED is added already, by this or another address.
    AlreadyAdded,

    // Not an IP address or host name.
    InvalidAddress,

    // Nothing answered at the address in time.
    Unreachable,

    // Something answered, but not as a WLED does.
    NotWled,
}
