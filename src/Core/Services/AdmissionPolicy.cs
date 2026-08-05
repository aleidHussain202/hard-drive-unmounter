namespace HardDriveUnmounter.Core;

/// <summary>
/// Gates which drives the tool is allowed to touch. Removable + USB/eSATA only;
/// the OS volume is always refused, even under force.
/// </summary>
public static class AdmissionPolicy
{
    /// <summary>Returns whether <paramref name="drive"/> may be ejected, with the refusal reason.</summary>
    public static bool CanTarget(DriveInfo drive, out RefusalReason? reason)
    {
        if (drive.IsSystemVolume)
        {
            reason = RefusalReason.SystemVolume;
            return false;
        }

        if (!DriveCatalog.IsRecognizedTarget(drive))
        {
            reason = RefusalReason.NotRemovable;
            return false;
        }

        reason = null;
        return true;
    }
}