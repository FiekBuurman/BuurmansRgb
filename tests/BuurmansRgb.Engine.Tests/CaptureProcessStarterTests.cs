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

    [Fact]
    public void Start_WhenItKeepsFailing_LimitsTheLog()
    {
        // Arrange
        const string program = "missing-many-times.exe";
        using var starter = new CaptureProcessStarter(Path.Combine(AppContext.BaseDirectory, program));
        using var trace = new TraceCapture();

        // Act
        for (var attempt = 0; attempt < CaptureProcessLog.MaximumLines + 10; attempt++)
        {
            starter.Start();
        }

        // Assert
        Assert.Equal(CaptureProcessLog.MaximumLines, trace.Messages.Count(message => message.Contains(program, StringComparison.Ordinal)));
    }

    [Fact]
    public void Dispose_WhenTheProcessRuns_LogsItsStartAndExitCode()
    {
        // Arrange
        using var trace = new TraceCapture();
        var process = _starter.Start();
        Assert.NotNull(process);

        // Act
        process.Dispose();

        // Assert
        var id = ((CaptureProcess)process).Id;
        Assert.Contains($"The capture process started, with process id {id}.", trace.Messages);
        Assert.Contains($"The capture process {id} stopped with exit code 0 (0x00000000).", trace.Messages);
    }

    [Fact]
    public void Dispose_WhenTheProcessWasKilled_LogsItsExitCode()
    {
        // Arrange
        using var trace = new TraceCapture();
        var process = _starter.Start();
        Assert.NotNull(process);
        using var running = Find(process);
        running.Kill();

        // Act
        process.Dispose();

        // Assert
        Assert.Contains($"The capture process {running.Id} stopped with exit code -1 (0xFFFFFFFF).", trace.Messages);
    }

    [Fact]
    public async Task Dispose_WhenTheProcessFailed_LogsItsOwnLinesBeforeTheExitCode()
    {
        // Arrange
        using var trace = new TraceCapture();
        var process = _starter.Start();
        Assert.NotNull(process);
        using var running = Find(process);
        process.Send("dance");
        await running.WaitForExitAsync(TestCancellation.Ct).WaitAsync(TestTimeouts.Long, TestCancellation.Ct);

        // Act
        process.Dispose();

        // Assert
        var messages = trace.Messages.ToList();
        var reason = messages.IndexOf($"Capture process {running.Id}: The capture process got a command it does not know.");
        var stop = messages.IndexOf($"The capture process {running.Id} stopped with exit code {running.ExitCode} (0x{running.ExitCode:X8}).");
        Assert.InRange(reason, 0, stop - 1);
        Assert.NotEqual(0, running.ExitCode);
    }

    private static Process Find(ICaptureProcess process)
    {
        var running = Process.GetProcessById(((CaptureProcess)process).Id);

        // Opens the handle now, so the exit code can be read after the process is gone.
        _ = running.SafeHandle;
        return running;
    }
}
