namespace BuurmansRgb.Capture.Recovery;

internal readonly record struct CaptureFailure(CaptureStep Step, int ErrorCode);
