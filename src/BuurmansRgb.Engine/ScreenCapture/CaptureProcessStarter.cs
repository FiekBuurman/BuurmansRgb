using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using BuurmansRgb.Screen.Processes;

namespace BuurmansRgb.Engine.ScreenCapture;

internal sealed class CaptureProcessStarter(string executablePath) : ICaptureProcessStarter, IDisposable
{
    public const string ExecutableName = "BuurmansRgb.Capture.exe";

    private static readonly UTF8Encoding InputEncoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly CaptureProcessLog _log = new(TimeProvider.System);
    private ChildProcessJob? _job;

    public static CaptureProcessStarter NextToEngine() => new(Path.Combine(AppContext.BaseDirectory, ExecutableName));

    public ICaptureProcess? Start()
    {
        // Pipes without a name: no other process can open them, or offer images of its own.
        var startInfo = new ProcessStartInfo(executablePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = InputEncoding,
        };
        CaptureProcess? captureProcess = null;
        try
        {
            _job ??= new ChildProcessJob();
            var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            captureProcess = new CaptureProcess(process, _log);
            _job.Add(process);
            return captureProcess;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            _log.Error(exception);
            captureProcess?.Dispose();
            return null;
        }
    }

    public void Dispose() => _job?.Dispose();
}
