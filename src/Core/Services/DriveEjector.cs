using System.Security.Principal;

namespace HardDriveUnmounter.Core;

/// <summary>Result of a DriveEjector request.</summary>
public sealed record EjectOutcome(
    OverallOutcome Outcome,
    string Message,
    IReadOnlyList<BlockingProcess> Blockers);

/// <summary>
/// Orchestrates the escalation ladder. Levels 1–3 are non-destructive; level 4 (kill)
/// is the user's explicit, opt-in exception that runs only after explicit confirmation.
/// </summary>
public static class DriveEjector
{
    /// <summary>
    /// Ejects <paramref name="drive"/> at the requested force level. The
    /// <paramref name="confirm"/> callback is invoked for level-3 (non-destructive force
    /// confirmation) and level-4 (kill + data-loss warning); return true to proceed.
    /// </summary>
    public static EjectOutcome Eject(
        DriveInfo drive,
        ForceMode mode,
        Func<ConfirmKind, IReadOnlyList<BlockingProcess>, bool> confirm)
    {
        if (!AdmissionPolicy.CanTarget(drive, out var reason))
            return reason switch
            {
                RefusalReason.SystemVolume => Refuse("Refusing to eject the system volume."),
                _ => Refuse("Refusing: the drive is not a removable/USB drive."),
            };

        if (mode == ForceMode.Kill && !IsElevated())
            return new(OverallOutcome.AdminRequired,
                "Level 4 (terminate blocking processes) requires an elevated (Administrator) process.", []);

        IReadOnlyList<BlockingProcess> blockers = BusyDetector.FindBlockers(drive);
        bool locked = BusyDetector.ProbeLocked(drive);
        bool busy = blockers.Count > 0 || locked;

        switch (mode)
        {
            case ForceMode.Safe:
                if (busy)
                    return new(OverallOutcome.BusyNotTouched,
                        "Drive is in use. Close the processes below, or escalate with --force / --kill.",
                        blockers);
                return PerformEject(drive);

            case ForceMode.Unmount:
                UnmountResult u = TryUnmount(drive, force: false);
                if (u == UnmountResult.Busy)
                    return new(OverallOutcome.BusyNotTouched,
                        "The volume refused to unmount (still busy). Escalate with --force.", blockers);
                if (u == UnmountResult.Failed)
                    return new(OverallOutcome.Failed, "Failed to unmount the volume.", blockers);
                return PerformEject(drive);

            case ForceMode.Force:
                if (!confirm(ConfirmKind.Level3ForceConfirm, blockers))
                    return new(OverallOutcome.Cancelled, "Cancelled.", blockers);
                UnmountResult uf = VolumeUnmounter.Unmount(drive, force: true);
                if (uf == UnmountResult.Busy)
                    return new(OverallOutcome.BusyNotTouched, "The volume could not be forced off (still busy).", blockers);
                if (uf == UnmountResult.Failed)
                    return new(OverallOutcome.Failed, "The volume could not be forced off.", blockers);
                return PerformEject(drive);

            case ForceMode.Kill:
                if (blockers.Count == 0)
                    return PerformEject(drive);
                if (!confirm(ConfirmKind.Level4KillConfirm, blockers))
                    return new(OverallOutcome.Cancelled, "Cancelled.", blockers);
                int killed = ProcessKiller.Terminate(blockers);
                if (killed == 0)
                    return new(OverallOutcome.Failed, "No blocking process could be terminated.", blockers);
                Thread.Sleep(500); // let the kernel release the handles
                VolumeUnmounter.Unmount(drive, force: true);
                return PerformEject(drive);

            default:
                return new(OverallOutcome.Failed, "Unknown force mode.", blockers);
        }
    }

    private static EjectOutcome PerformEject(DriveInfo drive)
    {
        if (drive.DeviceNumber < 0)
            return new(OverallOutcome.Failed, "Could not resolve the disk for this volume.", []);

        var target = DeviceRemover.Find(drive.DeviceNumber);
        if (target is null)
            return new(OverallOutcome.Failed, "No removable device found to eject for this volume.", []);

        try
        {
            var result = DeviceRemover.Eject(target);
            return result switch
            {
                EjectResult.Ok => new(OverallOutcome.Ejected, "Device ejected.", []),
                EjectResult.AlreadyAbsent => new(OverallOutcome.Ejected, "Device already removed.", []),
                EjectResult.DeviceInUse => new(OverallOutcome.BusyNotTouched,
                    "The device is still in use and could not be ejected.", []),
                _ => new(OverallOutcome.Failed, $"Software eject failed ({result}).", []),
            };
        }
        finally
        {
            DeviceRemover.Release(target);
        }
    }

    private static UnmountResult TryUnmount(DriveInfo drive, bool force)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            UnmountResult r = VolumeUnmounter.Unmount(drive, force);
            if (r != UnmountResult.Busy)
                return r;
            Thread.Sleep(400);
        }
        return UnmountResult.Busy;
    }

    private static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static EjectOutcome Refuse(string message) =>
        new(OverallOutcome.Refused, message, []);
}