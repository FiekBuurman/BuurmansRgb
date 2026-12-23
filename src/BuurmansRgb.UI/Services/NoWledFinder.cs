namespace BuurmansRgb.UI.Services;

public sealed class NoWledFinder : IWledFinder
{
    public static NoWledFinder Instance { get; } = new();

    private NoWledFinder()
    {
    }

    public Task<IReadOnlyList<FoundWled>> FindAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<FoundWled>>([]);
}
