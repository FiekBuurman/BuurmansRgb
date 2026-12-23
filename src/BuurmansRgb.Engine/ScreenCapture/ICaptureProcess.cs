namespace BuurmansRgb.Engine.ScreenCapture;

// The process that captures the monitors. Disposing it stops it, and waits only shortly.
internal interface ICaptureProcess : IDisposable
{
    // The images, as FrameMessage; ends when the process ends.
    Stream Frames { get; }

    // Throws an IOException when the process is gone.
    void Send(string line);
}
