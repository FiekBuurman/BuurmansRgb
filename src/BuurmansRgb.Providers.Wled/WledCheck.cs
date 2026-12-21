namespace BuurmansRgb.Providers.Wled;

// What trying or adding an address came to; Name and LedCount only when a WLED answered.
public sealed record WledCheck(WledCheckOutcome Outcome, string? Name = null, int LedCount = 0);
