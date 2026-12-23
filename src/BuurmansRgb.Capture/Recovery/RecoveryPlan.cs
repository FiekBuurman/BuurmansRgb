namespace BuurmansRgb.Capture.Recovery;

internal readonly record struct RecoveryPlan(bool ShouldReplaceDevice, TimeSpan Delay);
