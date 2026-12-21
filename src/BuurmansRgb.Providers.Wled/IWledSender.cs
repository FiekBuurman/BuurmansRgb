using System.Net;

namespace BuurmansRgb.Providers.Wled;

internal interface IWledSender : IDisposable
{
    void Send(SocketAddress address, ReadOnlySpan<byte> packet);
}
