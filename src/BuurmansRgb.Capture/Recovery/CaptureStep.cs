namespace BuurmansRgb.Capture.Recovery;

internal enum CaptureStep
{
    FindMonitor,
    CreateDevice,
    OpenDuplication,
    AcquireFrame,
    ShrinkFrame,
}
