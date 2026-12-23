namespace BuurmansRgb.Contracts;

// What IEngineApi.TryWledAsync or AddWledAsync came to; Name and LedCount only when a WLED answered.
public sealed record WledProbeResult(WledProbeOutcome Outcome, string? Name = null, int LedCount = 0);
