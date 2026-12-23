using System.Diagnostics;
using BuurmansRgb.Engine.ScreenCapture;
using BuurmansRgb.Tests;

namespace BuurmansRgb.Engine.Tests;

// With the real program, that captures nothing before it is told to, so without a screen.
public sealed class CaptureProcessStarterTests : IDisposable
{
    private readonly CaptureProcessStarter _starter = CaptureProcessStarter.NextToEngine();

    public void Dispose() => _starter.Dispose();

    [Fact]
    public async Task Dispose_WhenTheProcessRuns_EndsIt()
    {
        // Arrange
        var process = _starter.Start();
        Assert.NotNull(process);
        using var running = Find(process);

        // Act
        process.Dispose();

        // Assert
        await running.WaitForExitAsync(TestCancellation.Ct).WaitAsync(TestTimeouts.Long, TestCancellation.Ct);
        Assert.Equal(0, running.ExitCode);
    }

    [Fact]
    public async Task DisposeStarter_WhenNobodyStoppedTheProcess_EndsIt()
    {
        // Arrange
        using var process = _starter.Start();
        Assert.NotNull(process);
        using var running = Find(process);

        // Act: what Windows does too when the engine is gone.
        _starter.Dispose();

        // Assert
        await running.WaitForExitAsync(TestCancellation.Ct).WaitAsync(TestTimeouts.Long, TestCancellation.Ct);
        Assert.True(running.HasExited);
    }

    [Fact]
    public async Task Frames_WhenTheProcessIsKilled_End()
    {
        // Arrange
        using var process = _starter.Start();
        Assert.NotNull(process);
        using var running = Find(process);

        // Act
        running.Kill();

        // Assert
        var length = await process.Frames.ReadAsync(new byte[1], TestCancellation.Ct).AsTask().WaitAsync(TestTimeouts.Long, TestCancellation.Ct);
        Assert.Equal(0, length);
    }

    [Fact]
    public void Start_WhenTheProgramIsNotThere_GivesNothing()
    {
        // Arrange
        using var starter = new CaptureProcessStarter(Path.Combine(AppContext.BaseDirectory, "missing.exe"));

        // Act
        var process = starter.Start();

        // Assert
        Assert.Null(process);
    }

    private static Process Find(ICaptureProcess process)
    {
        var running = Process.GetProcessById(((CaptureProcess)process).Id);

        // Opens the handle now, so the exit code can be read after the process is gone.
        _ = running.SafeHandle;
        return running;
    }
}
