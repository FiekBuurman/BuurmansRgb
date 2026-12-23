namespace BuurmansRgb.Capture;

internal static class Program
{
    private const int FailedExitCode = 1;

    // Started by hand there is no input, and the process ends at once.
    private static int Main()
    {
        using var input = new StreamReader(Console.OpenStandardInput());
        using var output = Console.OpenStandardOutput();
        using var host = new CaptureHost(input, output, monitor => new MonitorCapture(monitor), ExitAfterFailure);
        return host.Run() ? 0 : FailedExitCode;
    }

    // The engine sees that the process is gone, and starts a new one.
    private static void ExitAfterFailure(Exception exception)
    {
        Console.Error.WriteLine(exception);
        Environment.Exit(FailedExitCode);
    }
}
