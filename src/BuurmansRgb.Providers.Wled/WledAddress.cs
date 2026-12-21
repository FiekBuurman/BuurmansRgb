using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace BuurmansRgb.Providers.Wled;

internal static class WledAddress
{
    private static readonly string[] Schemes = ["http://", "https://"];

    public static bool TryNormalize(string? input, [NotNullWhen(true)] out string? host)
    {
        host = null;
        var text = input?.Trim() ?? "";
        foreach (var scheme in Schemes)
        {
            if (text.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            {
                text = text[scheme.Length..];
                break;
            }
        }

        var path = text.IndexOf('/', StringComparison.Ordinal);
        if (path >= 0)
        {
            text = text[..path];
        }

        if (text.Length == 0
            || text.Any(char.IsWhiteSpace)
            || text.Contains('@', StringComparison.Ordinal)
            || !Uri.TryCreate("http://" + text, UriKind.Absolute, out var uri)
            || uri.HostNameType is UriHostNameType.Unknown or UriHostNameType.Basic
            || (uri.HostNameType == UriHostNameType.IPv4 && text.Split(':')[0].Count(c => c == '.') != 3))
        {
            return false;
        }

        host = uri.IsDefaultPort ? uri.Host.ToLowerInvariant() : uri.Authority.ToLowerInvariant();
        return true;
    }

    public static Uri InfoUri(string host) => new($"http://{host}/json/info");

    public static async Task<IPEndPoint?> ResolveAsync(string host, int port, CancellationToken ct)
    {
        var name = new Uri($"http://{host}/").DnsSafeHost;
        if (IPAddress.TryParse(name, out var address))
        {
            return new IPEndPoint(address, port);
        }

        var addresses = await Dns.GetHostAddressesAsync(name, ct).ConfigureAwait(false);
        var chosen = addresses.FirstOrDefault(each => each.AddressFamily == AddressFamily.InterNetwork) ?? addresses.FirstOrDefault();
        return chosen is null ? null : new IPEndPoint(chosen, port);
    }
}
