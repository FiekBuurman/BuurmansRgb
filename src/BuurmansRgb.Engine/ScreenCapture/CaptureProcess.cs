using System.ComponentModel;
using System.Diagnostics;

namespace BuurmansRgb.Engine.ScreenCapture;

internal sealed class CaptureProcess : ICaptureProcess
{
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(2);

    private readonly Process _process;
    private readonly CaptureProcessLog _log;
    private readonly TaskCompletionSource _logLinesEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public CaptureProcess(Process process, CaptureProcessLog log)
    {
        _process = process;
        _log = log;
        Id = process.Id;
        _log.Information($"The capture process started, with process id {Id}.");
        _process.ErrorDataReceived += OnLogLine;
        _process.BeginErrorReadLine();
    }

    public int Id { get; }

    public Stream Frames => _process.StandardOutput.BaseStream;

    public void Send(string line)
    {
        _process.StandardInput.Write(line + "\n");
        _process.StandardInput.Flush();
    }

    public void Dispose()
    {
        try
        {
            // The process ends by itself when its input closes.
            _process.StandardInput.Close();
        }
        catch (IOException exception)
        {
            Trace.TraceWarning($"The input of the capture process was already closed: {exception.Message}");
        }

        try
        {
            if (_process.WaitForExit(StopTimeout))
            {
                _logLinesEnded.Task.Wait(StopTimeout);
                _log.Information($"The capture process {Id} stopped with exit code {_process.ExitCode} (0x{_process.ExitCode:X8}).");
            }
            else
            {
                Trace.TraceWarning("The capture process did not stop in time and is ended.");
                _process.Kill();
            }
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            Trace.TraceError(exception.ToString());
        }

        _process.Dispose();
    }

    private void OnLogLine(object sender, DataReceivedEventArgs e)
    {
        if (e.Data is null)
        {
            _logLinesEnded.TrySetResult();
            return;
        }

        _log.Information($"Capture process {Id}: {e.Data}");
    }
}
