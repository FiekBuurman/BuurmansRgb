namespace BuurmansRgb.UI.ViewModels;

public sealed record MonitorOption(string Id, string? Name, string DisplayName)
{
    // What a screen reader reads for the item.
    public override string ToString() => DisplayName;
}
