using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Maker.Core;

// A CLI shim can exit before its helpers, which may still hold stdout/stderr open.
// Kill(true) handles live process trees; this Windows job also owns orphaned helpers.
sealed class CliProcessGroup : IDisposable
{
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern SafeFileHandle CreateJobObjectW(nint attributes,nint name);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool AssignProcessToJobObject(SafeFileHandle job,SafeProcessHandle process);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool TerminateJobObject(SafeFileHandle job,uint exitCode);

    readonly SafeFileHandle job=CreateJobObjectW(0,0);
    public void Attach(Process process)
    {
        if(job.IsInvalid)throw new Win32Exception();
        if(!AssignProcessToJobObject(job,process.SafeHandle))
        {
            var error=new Win32Exception();
            if(!process.HasExited)throw error;
        }
    }
    public void Dispose()
    {
        using(job)
            if(!job.IsInvalid && !TerminateJobObject(job,1))throw new Win32Exception();
    }
}
