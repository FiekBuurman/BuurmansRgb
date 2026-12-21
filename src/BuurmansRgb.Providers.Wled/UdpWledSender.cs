using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace BuurmansRgb.Providers.Wled;

// Only sends: nothing reads from the sockets, so the engine opens no port that listens.
internal sealed class UdpWledSender : IWledSender
{
    private readonly Lock _gate = new();
    private Socket? _ipv4;
    private Socket? _ipv6;
    private bool _failing;
    private bool _disposed;

    public void Send(SocketAddress address, ReadOnlySpan<byte> packet)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                SocketFor(address.Family).SendTo(packet, SocketFlags.None, address);
                _failing = false;
            }
            catch (SocketException exception)
            {
                if (!_failing)
                {
                    _failing = true;
                    Trace.TraceWarning($"Sending colors to a WLED failed: {exception.Message}");
                }
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _ipv4?.Dispose();
            _ipv6?.Dispose();
        }
    }

    private Socket SocketFor(AddressFamily family) => family == AddressFamily.InterNetworkV6
        ? _ipv6 ??= new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp)
        : _ipv4 ??= new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
}
