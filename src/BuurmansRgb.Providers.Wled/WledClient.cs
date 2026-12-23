using System.Net.Sockets;

namespace BuurmansRgb.Providers.Wled;

// Asks a WLED for /json/info over HTTP. The HttpClient comes with the first question, so an engine
// without WLEDs has none.
internal sealed class WledClient(TimeSpan timeout) : IDisposable
{
    // Far more than the info of a WLED, which is a few KB.
    private const int MaxResponseBytes = 64 * 1024;

    private readonly Lock _gate = new();
    private HttpClient? _client;
    private bool _disposed;

    public async Task<WledReply> AskAsync(string host, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, WledAddress.InfoUri(host));
            request.Headers.ConnectionClose = true;
            using var response = await Client().SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return WledReply.NotWled;
            }

            var body = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            if (!WledInfo.TryParse(body, out var info))
            {
                return WledReply.NotWled;
            }

            var endPoint = await WledAddress.ResolveAsync(host, info.UdpPort, ct).ConfigureAwait(false);
            return endPoint is null ? WledReply.Unreachable : new WledReply(WledCheckOutcome.Found, info, endPoint);
        }
        catch (HttpRequestException)
        {
            return WledReply.Unreachable;
        }
        catch (SocketException)
        {
            return WledReply.Unreachable;
        }
        catch (ObjectDisposedException)
        {
            return WledReply.Unreachable;
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return WledReply.Unreachable;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _client?.Dispose();
        }
    }

    private HttpClient Client()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _client ??= new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false, AllowAutoRedirect = false })
            {
                Timeout = timeout,
                MaxResponseContentBufferSize = MaxResponseBytes,
            };
        }
    }
}
