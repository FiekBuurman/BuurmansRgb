namespace BuurmansRgb.UI.Services;

public interface IWledFinder
{
    Task<IReadOnlyList<FoundWled>> FindAsync(CancellationToken ct);
}
