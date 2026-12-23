using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.JobObjects;

namespace BuurmansRgb.Screen.Processes;

// Windows closes the handle when this process ends, however it ends, and then ends every process in the job.
public sealed unsafe class ChildProcessJob : IDisposable
{
    private HANDLE _job;

    public ChildProcessJob()
    {
        _job = PInvoke.CreateJobObject((SECURITY_ATTRIBUTES*)null, (PCWSTR)null);
        if (_job.IsNull)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        var limits = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        const JOBOBJECTINFOCLASS informationClass = JOBOBJECTINFOCLASS.JobObjectExtendedLimitInformation;
        if (!PInvoke.SetInformationJobObject(_job, informationClass, &limits, (uint)sizeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION)))
        {
            var error = Marshal.GetLastPInvokeError();
            Dispose();
            throw new Win32Exception(error);
        }
    }

    public void Add(Process process)
    {
        if (!PInvoke.AssignProcessToJobObject(_job, (HANDLE)process.Handle))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    public void Dispose()
    {
        if (_job.IsNull)
        {
            return;
        }

        PInvoke.CloseHandle(_job);
        _job = default;
    }
}
