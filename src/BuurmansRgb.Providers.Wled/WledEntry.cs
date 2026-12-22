namespace BuurmansRgb.Providers.Wled;

// A WLED as settings.json keeps it. Id, Name and LedCount are what the WLED told the last time it
// answered; null and 0 for one that never did.
public sealed record WledEntry(string Host, string? Id, string? Name, int LedCount);
