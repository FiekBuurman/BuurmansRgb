using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace BuurmansRgb.Providers.Wled.Testing;

// A WLED on 127.0.0.1: /json/info and /json/state over HTTP, and the UDP packets it receives. One
// that is not reachable closes each HTTP connection without an answer; one that is no WLED answers
// 404. It keeps receiving UDP either way, so a test can see that nothing went out.
public sealed class FakeWled : IDisposable
{
    private const int MaxRequestBytes = 8 * 1024;

    private readonly TcpListener _http;
    private readonly Socket _udp;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Lock _gate = new();
    private readonly List<byte[]> _packets = [];
    private readonly List<string> _requests = [];
    private readonly Task _serving;
    private readonly Task _receiving;
    private string _name;
    private string _mac;
    private int _ledCount;
    private bool _isReachable = true;
    private bool _isWled = true;
    private bool _isHanging;

    private FakeWled(string name, string mac, int ledCount)
    {
        _name = name;
        _mac = mac;
        _ledCount = ledCount;
        _http = new TcpListener(IPAddress.Loopback, 0);
        _http.Start();
        _udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        _udp.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        _serving = Task.Run(ServeAsync);
        _receiving = Task.Run(ReceiveAsync);
    }

    public static FakeWled Start(string name = "WLED-Bureau", string mac = "a8:42:e3:01:02:03", int ledCount = 120) =>
        new(name, mac, ledCount);

    public string Host => $"127.0.0.1:{((IPEndPoint)_http.LocalEndpoint).Port}";

    public int UdpPort => ((IPEndPoint)_udp.LocalEndPoint!).Port;

    public string Name
    {
        get { lock (_gate) { return _name; } }
        set { lock (_gate) { _name = value; } }
    }

    public string Mac
    {
        get { lock (_gate) { return _mac; } }
        set { lock (_gate) { _mac = value; } }
    }

    public int LedCount
    {
        get { lock (_gate) { return _ledCount; } }
        set { lock (_gate) { _ledCount = value; } }
    }

    public bool IsReachable
    {
        get { lock (_gate) { return _isReachable; } }
        set { lock (_gate) { _isReachable = value; } }
    }

    public bool IsWled
    {
        get { lock (_gate) { return _isWled; } }
        set { lock (_gate) { _isWled = value; } }
    }

    public bool IsHanging
    {
        get { lock (_gate) { return _isHanging; } }
        set { lock (_gate) { _isHanging = value; } }
    }

    public IReadOnlyList<byte[]> Packets
    {
        get { lock (_gate) { return [.. _packets]; } }
    }

    // The method and path of every HTTP request, such as "GET /json/info".
    public IReadOnlyList<string> Requests
    {
        get { lock (_gate) { return [.. _requests]; } }
    }

    public void ClearPackets()
    {
        lock (_gate)
        {
            _packets.Clear();
        }
    }

    public void Dispose()
    {
        _stopping.Cancel();
        _http.Stop();
        _udp.Dispose();
        Task.WhenAll(_serving, _receiving).Wait(TimeSpan.FromSeconds(5));
        _stopping.Dispose();
    }

    private async Task ServeAsync()
    {
        while (!_stopping.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _http.AcceptTcpClientAsync(_stopping.Token);
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = Task.Run(() => AnswerAsync(client));
        }
    }

    private async Task AnswerAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                if (!IsReachable)
                {
                    client.Client.LingerState = new LingerOption(true, 0);
                    return;
                }

                if (IsHanging)
                {
                    await Task.Delay(Timeout.Infinite, _stopping.Token);
                }

                var stream = client.GetStream();
                var request = await ReadRequestAsync(stream);
                var line = request.Split("\r\n", 2)[0].Split(' ');
                var method = line[0];
                var path = line.Length > 1 ? line[1] : "";
                lock (_gate)
                {
                    _requests.Add($"{method} {path}");
                }

                var body = !IsWled ? null : path switch
                {
                    "/json/info" => InfoJson(),
                    "/json/state" => """{"on":true,"bri":128}""",
                    _ => null,
                };
                var status = body is null ? "404 Not Found" : "200 OK";
                var content = Encoding.UTF8.GetBytes(body ?? "Not found");
                var head = Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 {status}\r\nContent-Type: application/json\r\nContent-Length: {content.Length}\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(head, _stopping.Token);
                await stream.WriteAsync(content, _stopping.Token);
            }
            catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
            }
        }
    }

    private async Task<string> ReadRequestAsync(NetworkStream stream)
    {
        var buffer = new byte[MaxRequestBytes];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), _stopping.Token);
            if (read == 0)
            {
                break;
            }

            length += read;
            if (Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                break;
            }
        }

        return Encoding.ASCII.GetString(buffer, 0, length);
    }

    private string InfoJson()
    {
        lock (_gate)
        {
            return JsonSerializer.Serialize(new
            {
                ver = "0.15.0",
                leds = new { count = _ledCount },
                name = _name,
                udpport = UdpPort,
                mac = _mac,
            });
        }
    }

    private async Task ReceiveAsync()
    {
        var buffer = new byte[65536];
        EndPoint from = new IPEndPoint(IPAddress.Any, 0);
        while (!_stopping.IsCancellationRequested)
        {
            try
            {
                var received = await _udp.ReceiveFromAsync(buffer, SocketFlags.None, from, _stopping.Token);
                lock (_gate)
                {
                    _packets.Add(buffer[..received.ReceivedBytes]);
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }
        }
    }
}
