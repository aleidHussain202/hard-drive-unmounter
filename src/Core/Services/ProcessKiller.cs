using HardDriveUnmounter.Core.Interop;

namespace HardDriveUnmounter.Core;

/// <summary>Level-4 only. Terminates the blocking processes that hold a target volume open.</summary>
public static class ProcessKiller
{
    /// <summary>Terminates each listed process; returns the number successfully terminated.</summary>
    public static int Terminate(IEnumerable<BlockingProcess> processes)
    {
        int killed = 0;
        foreach (var p in processes)
        {
            IntPtr h = Kernel32.OpenProcess(Kernel32.PROCESS_TERMINATE, false, (uint)p.ProcessId);
            if (h == IntPtr.Zero)
                continue;
            try
            {
                if (Kernel32.TerminateProcess(h, 1) || p.ProcessId == Environment.ProcessId)
                    killed++;
            }
            finally { Kernel32.CloseHandle(h); }
        }
        return killed;
    }
}