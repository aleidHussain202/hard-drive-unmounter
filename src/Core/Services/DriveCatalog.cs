using System.Text;
using HardDriveUnmounter.Core.Interop;

namespace HardDriveUnmounter.Core;

/// <summary>Enumerates logical drives and resolves their removable/USB + device characteristics.</summary>
public static class DriveCatalog
{
    /// <summary>Enumerates fixed/removable/CD-ROM drives, resolving bus/removable/device-number.</summary>
    public static IReadOnlyList<DriveInfo> Enumerate()
    {
        var result = new List<DriveInfo>();
        uint mask = Kernel32.GetLogicalDrives();
        char systemDrive = SystemDriveLetter;

        for (char c = 'A'; c <= 'Z'; c++)
        {
            if ((mask & (1u << (c - 'A'))) == 0)
                continue;

            string root = $"{c}:\\";
            uint type = Kernel32.GetDriveTypeW(root);
            if (type is not (Kernel32.DRIVE_REMOVABLE or Kernel32.DRIVE_FIXED or Kernel32.DRIVE_CDROM))
                continue; // skip remote, ramdisk, unknown

            GetVolumeProps(root, out string? label, out string? fs);

            DriveBusType bus = DriveBusType.Unknown;
            bool removable = type == Kernel32.DRIVE_REMOVABLE;
            int devNum = -1;

            IntPtr h = VolumeHandle.Open($@"\\.\{c}:");
            if (h != Kernel32.INVALID_HANDLE_VALUE)
            {
                try
                {
                    var (b, rem) = DeviceInfo.QueryBus(h);
                    bus = b;
                    removable |= rem;
                    // Win32's RemovableMedia flag stays false for USB *external hard
                    // disks* (Windows reports them DRIVE_FIXED), even though they are
                    // safely ejectable. A drive on a removable-capable bus (USB/eSATA)
                    // is removable too, so the UI lists only genuinely fixed disks (C:)
                    // as non-removable.
                    removable |= bus is DriveBusType.Usb or DriveBusType.ESata;
                    devNum = DeviceInfo.GetDeviceNumber(h);
                }
                finally { Kernel32.CloseHandle(h); }
            }

            result.Add(new DriveInfo(
                Letter: c,
                MountPoint: root,
                VolumeGuid: GetVolumeGuid(root),
                Label: label,
                FileSystem: fs,
                BusType: bus,
                IsRemoveable: removable,
                DeviceNumber: devNum,
                IsSystemVolume: c == systemDrive));
        }
        return result;
    }

    /// <summary>Whether a drive qualifies as a target: removable or on a removable-capable bus.</summary>
    public static bool IsRecognizedTarget(DriveInfo d) =>
        d.IsRemoveable ||
        d.BusType is DriveBusType.Usb or DriveBusType.ESata;

    /// <summary>The letter of the volume that holds the OS (e.g. 'C').</summary>
    private static char SystemDriveLetter
    {
        get
        {
            string? drive = Environment.GetEnvironmentVariable("SystemDrive");
            if (!string.IsNullOrEmpty(drive) && char.IsLetter(drive[0]))
                return char.ToUpper(drive[0]);
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (windows.Length > 0 && char.IsLetter(windows[0]))
                return char.ToUpper(windows[0]);
            return '\0';
        }
    }

    private static string GetVolumeGuid(string root)
    {
        var sb = new StringBuilder(256);
        return Kernel32.GetVolumeNameForVolumeMountPointW(root, sb, (uint)sb.Capacity)
            ? sb.ToString()
            : string.Empty;
    }

    private static void GetVolumeProps(string root, out string? label, out string? fs)
    {
        var volName = new StringBuilder(261);
        var fsName = new StringBuilder(129);
        if (Kernel32.GetVolumeInformationW(
                root, volName, (uint)volName.Capacity,
                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                fsName, (uint)fsName.Capacity))
        {
            label = string.IsNullOrWhiteSpace(volName.ToString()) ? null : volName.ToString();
            fs = string.IsNullOrWhiteSpace(fsName.ToString()) ? null : fsName.ToString();
        }
        else
        {
            label = null;
            fs = null;
        }
    }
}