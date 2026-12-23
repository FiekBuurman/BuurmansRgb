using System.Net;
using System.Net.Sockets;

namespace BuurmansRgb.UI.Tests;

// Answers each question on 127.0.0.1 with the given packets, so no test asks anything on the
// network and Windows Firewall has nothing to ask.
internal sealed class FakeMdnsResponder : IDisposable
{
    private readonly Socket _socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    private readonly IReadOnlyList<byte[]> _answers;
    private readonly int _firstAnswered;
    private readonly Task _answering;
    private int _questions;

    public FakeMdnsResponder(IReadOnlyList<byte[]> answers, int firstAnswered = 1)
    {
        _answers = answers;
        _firstAnswered = firstAnswered;
        _socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        _answering = Task.Run(AnswerAsync);
    }

    public IPEndPoint EndPoint => (IPEndPoint)_socket.LocalEndPoint!;

    public int Questions => Volatile.Read(ref _questions);

    public void Dispose()
    {
        _socket.Dispose();
        _answering.Wait(TimeSpan.FromSeconds(10));
    }

    private async Task AnswerAsync()
    {
        var buffer = new byte[1500];
        try
        {
            while (true)
            {
                var question = await _socket.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0));
                if (Interlocked.Increment(ref _questions) < _firstAnswered)
                {
                    continue;
                }

                foreach (var answer in _answers)
                {
                    await _socket.SendToAsync(answer, SocketFlags.None, question.RemoteEndPoint);
                }
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
        }
    }
}
