using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace BuurmansRgb.UI.Services;

internal sealed class MdnsWledFinder(Func<IReadOnlyList<IPAddress>> adapters, IPEndPoint target, TimeSpan queryInterval) : IWledFinder
{
    public const int MaxFound = 64;

    // Windows Firewall lets answers to a multicast question through for three seconds. The search
    // is over by then, so no answer arrives that Windows would ask the user about.
    private const int QueryCount = 3;
    private const int MulticastTimeToLive = 255;

    private static readonly IPEndPoint MulticastEndPoint = new(IPAddress.Parse("224.0.0.251"), 5353);
    private static readonly IPEndPoint AnyEndPoint = new(IPAddress.Any, 0);

    public MdnsWledFinder()
        : this(AdapterAddresses, MulticastEndPoint, TimeSpan.FromSeconds(1))
    {
    }

    public Task<IReadOnlyList<FoundWled>> FindAsync(CancellationToken ct) => Task.Run(() => FindOnAllAdaptersAsync(ct), ct);

    private async Task<IReadOnlyList<FoundWled>> FindOnAllAdaptersAsync(CancellationToken ct)
    {
        var addresses = adapters();
        if (addresses.Count == 0)
        {
            throw new IOException("There is no network adapter to search for WLEDs on.");
        }

        using var end = CancellationTokenSource.CreateLinkedTokenSource(ct);
        end.CancelAfter(queryInterval * QueryCount);
        var searches = addresses.Select(adapter => TryFindAsync(adapter, end.Token)).ToList();
        var results = await Task.WhenAll(searches).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (results.All(result => result.Error is not null && result.Found.Count == 0))
        {
            throw new IOException("No network adapter could send the search for WLEDs.", results[0].Error);
        }

        var found = new List<FoundWled>();
        foreach (var wled in results.SelectMany(result => result.Found))
        {
            Merge(found, wled);
        }

        return found;
    }

    private async Task<(List<FoundWled> Found, SocketException? Error)> TryFindAsync(IPAddress adapter, CancellationToken end)
    {
        var found = new List<FoundWled>();
        try
        {
            // Never bound to a port: sending gives the socket a temporary one, as with any DNS
            // question, so Windows does not see an app that starts to listen.
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, adapter.GetAddressBytes());
            socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, MulticastTimeToLive);
            var query = MdnsWledMessage.CreateQuery();
            await socket.SendToAsync(query, SocketFlags.None, target, end).ConfigureAwait(false);
            await Task.WhenAll(RepeatAsync(socket, query, end), ReceiveAsync(socket, found, end)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (end.IsCancellationRequested)
        {
        }
        catch (SocketException exception)
        {
            Trace.TraceWarning($"Searching for WLEDs on one network adapter failed: {exception.Message}");
            return (found, exception);
        }

        return (found, null);
    }

    private async Task RepeatAsync(Socket socket, byte[] query, CancellationToken end)
    {
        for (var sent = 1; sent < QueryCount; sent++)
        {
            await Task.Delay(queryInterval, end).ConfigureAwait(false);
            await socket.SendToAsync(query, SocketFlags.None, target, end).ConfigureAwait(false);
        }
    }

    private static async Task ReceiveAsync(Socket socket, List<FoundWled> found, CancellationToken end)
    {
        var buffer = new byte[MdnsWledMessage.MaxLength];
        while (!end.IsCancellationRequested)
        {
            try
            {
                var received = await socket.ReceiveFromAsync(buffer, SocketFlags.None, AnyEndPoint, end).ConfigureAwait(false);
                foreach (var wled in MdnsWledMessage.Read(buffer.AsSpan(0, received.ReceivedBytes)))
                {
                    Merge(found, wled);
                }
            }
            catch (SocketException exception) when (exception.SocketErrorCode is SocketError.MessageSize or SocketError.ConnectionReset)
            {
                // One packet that is too long, or one computer that refused the question; others may still answer.
            }
        }
    }

    private static void Merge(List<FoundWled> found, FoundWled wled)
    {
        var index = found.FindIndex(known => known.IsSameAs(wled));
        if (index >= 0)
        {
            var known = found[index];
            found[index] = new FoundWled(known.Host ?? wled.Host, known.IpAddress ?? wled.IpAddress, known.Id ?? wled.Id);
        }
        else if (found.Count < MaxFound)
        {
            found.Add(wled);
        }
    }

    private static IReadOnlyList<IPAddress> AdapterAddresses() =>
    [
        .. NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up
                && adapter.SupportsMulticast
                && adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Select(adapter => adapter.GetIPProperties().UnicastAddresses
                .Select(unicast => unicast.Address)
                .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork))
            .OfType<IPAddress>(),
    ];
}
