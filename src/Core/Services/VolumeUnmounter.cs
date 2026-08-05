using HardDriveUnmounter.Core.Interop;

namespace HardDriveUnmounter.Core;

/// <summary>
/// Executes the volume lock / unmount / dismiss ladder. Non-destructive: it removes
/// the volume's mount point without touching stored data, even when handles are open
/// (for force mode, FSCTL_DISMISS_VOLUME takes the volume offline).
/// </summary>
public static class VolumeUnmounter
{
    /// <summary>
    /// Locks, unmounts (and in force mode dismisses) the volume behind a drive letter.
    /// </summary>
    public static UnmountResult Unmount(DriveInfo drive, bool force)
    {
        IntPtr h = VolumeHandle.Open($@"\\.\{drive.Letter}:", forWrite: true);
        if (h == Kernel32.INVALID_HANDLE_VALUE)
            return UnmountResult.Failed;

        try
        {
            bool locked = VolumeHandle.IoControl(h, Kernel32.FSCTL_LOCK_VOLUME, null, null, out int lockErr);
            if (!locked && !force)
                return MapLockError(lockErr); // brief: still-busy if handles are open

            bool unmounted = VolumeHandle.IoControl(h, Kernel32.FSCTL_UNMOUNT_VOLUME, null, null, out int umErr);
            if (unmounted)
            {
                // Dismiss removes the drive-letter mount; best-effort (handle may be invalid after unmount).
                VolumeHandle.IoControl(h, Kernel32.FSCTL_DISMISS_VOLUME, null, null, out _);
                return UnmountResult.Succeeded;
            }

            if (!force)
                return MapLockError(umErr);

            // Force: dismiss the volume even though unmount refused.
            bool dismissed = VolumeHandle.IoControl(h, Kernel32.FSCTL_DISMISS_VOLUME, null, null, out _);
            return dismissed ? UnmountResult.Succeeded : UnmountResult.Busy;
        }
        finally
        {
            Kernel32.CloseHandle(h);
        }
    }

    private static UnmountResult MapLockError(int e) =>
        e is Kernel32.ERROR_ACCESS_DENIED or Kernel32.ERROR_DRIVE_LOCKED or Kernel32.ERROR_BUSY
            or Kernel32.ERROR_SHARING_VIOLATION or Kernel32.ERROR_LOCK_VIOLATION
            ? UnmountResult.Busy
            : UnmountResult.Failed;
}