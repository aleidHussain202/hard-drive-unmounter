namespace HardDriveUnmounter.Core;

/// <summary>Storage bus type, matching STORAGE_BUS_TYPE values from the Windows SDK.</summary>
public enum DriveBusType
{
    Unknown = 0x00,
    Scsi = 0x01,
    Atapi = 0x02,
    Ata = 0x03,
    Ieee1394 = 0x04,
    Ssa = 0x05,
    Fibre = 0x06,
    Usb = 0x07,
    Raid = 0x08,
    ESata = 0x09, // 0x09 is actually iSCSI in the SDK; kept as an eSATA hot-swap token for the target check
    Sas = 0x0A,
    Sata = 0x0B,
    Sd = 0x0C,
    Mmc = 0x0D,
    Virtual = 0x0E,
    FileBackedVirtual = 0x0F,
    StorageSpaces = 0x10,
    Nvme = 0x11,
}

/// <summary>A single logical drive/volume that the tool can consider targeting.</summary>
public sealed record DriveInfo(
    char Letter,
    string MountPoint,        // e.g. "E:\\"
    string VolumeGuid,        // e.g. "\\\\?\\Volume{...}\\"
    string? Label,
    string? FileSystem,
    DriveBusType BusType,
    bool IsRemoveable,
    int DeviceNumber,         // -1 if unknown
    bool IsSystemVolume)
{
    public string DisplayName => $"{Letter}: {Label ?? "(no label)"}";
}

/// <summary>A logical drive plus how it looks in the GUI list.</summary>
public sealed record DriveRow(
    DriveInfo Drive,
    bool IsRecognized,        // removable/USB (targetable)
    bool IsBusy);

/// <summary>A process that holds the target volume open.</summary>
public sealed record BlockingProcess(int ProcessId, string Name)
{
    public override string ToString() => $"{Name} (PID {ProcessId})";
}

/// <summary>Why a drive was refused as a target by <see cref="AdmissionPolicy"/>.</summary>
public enum RefusalReason
{
    NotRemovable,
    SystemVolume,
    UnknownDrive,
}

/// <summary>Outcome of the volume lock/unmount/dismiss sequence.</summary>
public enum UnmountResult
{
    Succeeded,
    Busy,
    AccessDenied,
    Failed,
}

/// <summary>Outcome of the physical device eject step.</summary>
public enum EjectResult
{
    Ok,
    DeviceInUse,
    NotFound,
    AlreadyAbsent,
    AccessDenied,
    Failed,
}

/// <summary>Which escalation level a given eject request runs at.</summary>
public enum EscalationLevel
{
    Level1Safe = 1,
    Level2Unmount = 2,
    Level3ForceUnmount = 3,
    Level4Kill = 4,
}

/// <summary>The strategy's configured force: a single ladder position.</summary>
public enum ForceMode
{
    Safe,        // level 1
    Unmount,     // level 2
    Force,       // level 3
    Kill,        // level 4
}

/// <summary>Overall result returned to the caller of <see cref="DriveEjector.Eject"/>.</summary>
public enum OverallOutcome
{
    Ejected,
    BusyNotTouched,
    Cancelled,
    Refused,
    AdminRequired,
    Failed,
}

/// <summary>A permission/user decision requested during an eject.</summary>
public enum ConfirmKind
{
    Level3ForceConfirm,   // non-destructive force-unmount confirmation
    Level4KillConfirm,    // lists PIDs about to be terminated + data-loss warning
}