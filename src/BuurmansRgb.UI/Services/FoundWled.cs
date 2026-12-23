using BuurmansRgb.Contracts;

namespace BuurmansRgb.UI.Services;

public sealed record FoundWled(string? Host, string? IpAddress, string? Id)
{
    public bool IsSameAs(FoundWled other) => IsSame(other.Id, other.Host, other.IpAddress);

    public bool IsSameAs(WledDeviceInfo wled) => IsSame(wled.Id, wled.Host, wled.Host);

    // Two known ids decide on their own: a router may have given the address of one WLED to another.
    private bool IsSame(string? id, string? host, string? ipAddress) =>
        Id is not null && id is not null
            ? string.Equals(Id, id, StringComparison.OrdinalIgnoreCase)
            : IsSameAddress(Host, host) || IsSameAddress(IpAddress, ipAddress);

    private static bool IsSameAddress(string? address, string? other) =>
        address is not null && string.Equals(address, other, StringComparison.OrdinalIgnoreCase);
}
