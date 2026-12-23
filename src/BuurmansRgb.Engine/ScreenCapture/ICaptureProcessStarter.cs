namespace BuurmansRgb.Engine.ScreenCapture;

internal interface ICaptureProcessStarter
{
    // Null when it could not start; the reason is logged.
    ICaptureProcess? Start();
}
