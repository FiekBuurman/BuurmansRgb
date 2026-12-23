using BuurmansRgb.UI.Services;

namespace BuurmansRgb.UI.Tests;

internal sealed class FakeWledFinder : IWledFinder
{
    public List<FoundWled> Wleds { get; } = [];

    public Exception? Exception { get; set; }

    public Task? Gate { get; set; }

    public int SearchCount { get; private set; }

    public async Task<IReadOnlyList<FoundWled>> FindAsync(CancellationToken ct)
    {
        SearchCount++;
        if (Gate is { } gate)
        {
            await gate.WaitAsync(ct);
        }

        return Exception is null ? [.. Wleds] : throw Exception;
    }
}
