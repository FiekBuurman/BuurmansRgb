using System.ComponentModel;
using System.Diagnostics;

namespace BuurmansRgb.Engine.ScreenCapture;

internal sealed class CaptureProcess(Process process) : ICaptureProcess
{
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(2);

    public int Id => process.Id;

    public Stream Frames => process.StandardOutput.BaseStream;

    public void Send(string line)
    {
        process.StandardInput.Write(line + "\n");
        process.StandardInput.Flush();
    }

    public void Dispose()
    {
        try
        {
            // The process ends by itself when its input closes.
            process.StandardInput.Close();
        }
        catch (IOException exception)
        {
            Trace.TraceWarning($"The input of the capture process was already closed: {exception.Message}");
        }

        try
        {
            if (!process.WaitForExit(StopTimeout))
            {
                Trace.TraceWarning("The capture process did not stop in time and is ended.");
                process.Kill();
            }
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            Trace.TraceError(exception.ToString());
        }

        process.Dispose();
    }
}
