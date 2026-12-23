namespace BuurmansRgb.Capture.Loop;

internal readonly record struct CaptureRound(CaptureStatus Status, TimeSpan RecoveryDelay);
