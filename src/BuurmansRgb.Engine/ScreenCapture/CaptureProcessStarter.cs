using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using BuurmansRgb.Screen.Processes;

namespace BuurmansRgb.Engine.ScreenCapture;

internal sealed class CaptureProcessStarter(string executablePath) : ICaptureProcessStarter, IDisposable
{
    public const string ExecutableName = "BuurmansRgb.Capture.exe";

    private static readonly UTF8Encoding InputEncoding = new(encoderShouldEmitUTF8Identifier: false);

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
            StandardInputEncoding = InputEncoding,
        };
        Process? process = null;
        try
        {
            _job ??= new ChildProcessJob();
            process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            _job.Add(process);
            return new CaptureProcess(process);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            Trace.TraceError(exception.ToString());
            if (process is not null)
            {
                new CaptureProcess(process).Dispose();
            }

            return null;
        }
    }

    public void Dispose() => _job?.Dispose();
}
