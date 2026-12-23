namespace BuurmansRgb.Providers.Wled;

public sealed record WledStatus(string Host, string? Id, string Name, int LedCount, bool IsReachable);
