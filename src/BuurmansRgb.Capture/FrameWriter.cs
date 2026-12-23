using BuurmansRgb.Core;
using BuurmansRgb.Screen.Protocol;

namespace BuurmansRgb.Capture;

// Shared by the capture threads: a message goes out in one piece.
internal sealed class FrameWriter(Stream output)
{
    private readonly byte[] _buffer = new byte[FrameMessage.MaximumLength];
    private readonly Lock _lock = new();

    public void Write(byte slot, ScreenFrame frame)
    {
        lock (_lock)
        {
            var length = FrameMessage.Write(slot, frame, _buffer);
            output.Write(_buffer.AsSpan(0, length));
            output.Flush();
        }
    }
}
