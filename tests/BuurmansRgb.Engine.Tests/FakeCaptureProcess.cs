using System.Collections.Concurrent;
using System.IO.Pipes;
using BuurmansRgb.Core;
using BuurmansRgb.Engine.ScreenCapture;
using BuurmansRgb.Screen.Protocol;

namespace BuurmansRgb.Engine.Tests;

internal sealed class FakeCaptureProcess : ICaptureProcess
{
    private readonly AnonymousPipeServerStream _output = new(PipeDirection.Out);
    private readonly AnonymousPipeClientStream _frames;
    private long _timestamp;
    private volatile bool _isStopped;

    public FakeCaptureProcess() => _frames = new AnonymousPipeClientStream(PipeDirection.In, _output.ClientSafePipeHandle);

    public Stream Frames => _frames;

    public ConcurrentQueue<string> Lines { get; } = [];

    public bool IsStopped => _isStopped;

    public void Send(string line) => Lines.Enqueue(line);

    public void ShowImage(byte slot, RgbColor color)
    {
        var frame = new ScreenFrame();
        frame.Resize(4, 2, ++_timestamp).Fill(color);
        var message = new byte[FrameMessage.MaximumLength];
        SendBytes(message.AsSpan(0, FrameMessage.Write(slot, frame, message)));
    }

    public void SendBytes(ReadOnlySpan<byte> bytes) => _output.Write(bytes);

    public void Crash() => _output.Dispose();

    public void Dispose()
    {
        _isStopped = true;
        _output.Dispose();
    }
}
