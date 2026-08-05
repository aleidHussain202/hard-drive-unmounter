using HardDriveUnmounter.Core.Interop;

namespace HardDriveUnmounter.Core;

/// <summary>
/// Detects whether a volume is in use, and by whom.
/// Primary: Restart Manager (precise process list). Fallback: FSCTL_LOCK_VOLUME probe (cheap boolean).
/// </summary>
public static class BusyDetector
{
    /// <summary>
    /// True if the volume refuses a volume-lock, i.e. some process holds it open.
    /// The lock is released immediately (closing the handle unlocks).
    /// </summary>
    public static bool ProbeLocked(DriveInfo drive)
    {
        IntPtr h = VolumeHandle.Open($@"\\.\{drive.Letter}:", forWrite: true);
        if (h == Kernel32.INVALID_HANDLE_VALUE)
        {
            // Can't even open the volume — treat as busy (or absent; caller decides).
            return true;
        }
        try
        {
            bool ok = VolumeHandle.IoControl(h, Kernel32.FSCTL_LOCK_VOLUME, null, null, out _);
            return !ok;
        }
        finally { Kernel32.CloseHandle(h); }
    }

    /// <summary>Lists processes with the volume open, via the Restart Manager API.</summary>
    public static IReadOnlyList<BlockingProcess> FindBlockers(DriveInfo drive)
    {
        var resources = new List<string>();
        if (!string.IsNullOrEmpty(drive.VolumeGuid)) resources.Add(drive.VolumeGuid);
        if (!string.IsNullOrEmpty(drive.MountPoint)) resources.Add(drive.MountPoint);

        uint session = 0;
        int hr = RestartManager.RmStartSession(out session, 0, Guid.NewGuid().ToString("N"));
        if (hr != RestartManager.ERROR_SUCCESS)
            return [];

        try
        {
            hr = RestartManager.RmRegisterResources(session, (uint)resources.Count, resources.ToArray(), 0, IntPtr.Zero, 0, IntPtr.Zero);
            if (hr != RestartManager.ERROR_SUCCESS)
                return [];

            uint needed = 0, count = 0, rebootReasons = 0;
            hr = RestartManager.RmGetList(session, out needed, ref count, null, ref rebootReasons);
            if (hr != RestartManager.ERROR_MORE_DATA && hr != RestartManager.ERROR_SUCCESS)
                return [];
            if (needed == 0)
                return [];

            var infos = new RM_PROCESS_INFO[needed];
            count = needed;
            hr = RestartManager.RmGetList(session, out _, ref count, infos, ref rebootReasons);
            if (hr != RestartManager.ERROR_SUCCESS)
                return [];

            int self = Environment.ProcessId;
            var blockers = new List<BlockingProcess>();
            for (int i = 0; i < count; i++)
            {
                var info = infos[i];
                if (info.Process.dwProcessId == 0 || info.Process.dwProcessId == self)
                    continue;
                string name = string.IsNullOrWhiteSpace(info.strAppName)
                    ? (string.IsNullOrWhiteSpace(info.strServiceShortName) ? "unknown" : info.strServiceShortName)
                    : info.strAppName;
                blockers.Add(new BlockingProcess((int)info.Process.dwProcessId, name));
            }
            return blockers;
        }
        finally
        {
            RestartManager.RmEndSession(session);
        }
    }

    /// <summary>Combined busy check used by the `list` command.</summary>
    public static bool IsBusy(DriveInfo drive) => ProbeLocked(drive);
}