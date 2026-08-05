using System.Runtime.InteropServices;
using System.Text;

namespace HardDriveUnmounter.Core.Interop;

/// <summary>kernel32 P/Invoke surface for volume I/O and process handling.</summary>
internal static partial class Kernel32
{
    // Access / share flags
    internal const uint GENERIC_READ = 0x80000000;
    internal const uint GENERIC_WRITE = 0x40000000;
    internal const uint FILE_SHARE_READ = 0x00000001;
    internal const uint FILE_SHARE_WRITE = 0x00000002;
    internal const uint OPEN_EXISTING = 3;
    internal const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;
    internal const uint PROCESS_TERMINATE = 0x0001;

    internal static readonly IntPtr INVALID_HANDLE_VALUE = new(-1);

    // Drive types (GetDriveType)
    internal const uint DRIVE_UNKNOWN = 0;
    internal const uint DRIVE_NO_ROOT_DIR = 1;
    internal const uint DRIVE_REMOVABLE = 2;
    internal const uint DRIVE_FIXED = 3;
    internal const uint DRIVE_REMOTE = 4;
    internal const uint DRIVE_CDROM = 5;
    internal const uint DRIVE_RAMDISK = 6;

    // Win32 error codes
    internal const int ERROR_SUCCESS = 0;
    internal const int ERROR_ACCESS_DENIED = 5;
    internal const int ERROR_INVALID_HANDLE = 6;
    internal const int ERROR_NOT_READY = 21;
    internal const int ERROR_SHARING_VIOLATION = 32;
    internal const int ERROR_LOCK_VIOLATION = 33;
    internal const int ERROR_BUSY = 170;
    internal const int ERROR_DRIVE_LOCKED = 108;
    internal const int ERROR_NOT_SUPPORTED = 50;
    internal const int ERROR_DEVICE_REMOVED = 1617;
    internal const int ERROR_DEVICE_NOT_CONNECTED = 1167;
    internal const int ERROR_NOT_CONNECTED = 2250;

    // FSCTLs for the volume lock / unmount / dismiss ladder.
    internal const uint FSCTL_LOCK_VOLUME = 0x00090018;
    internal const uint FSCTL_UNMOUNT_VOLUME = 0x00090020;
    internal const uint FSCTL_DISMISS_VOLUME = 0x0009002C;
    internal const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
    internal const uint IOCTL_STORAGE_GET_DEVICE_NUMBER = 0x002D1080;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool DeviceIoControl(
        IntPtr hDevice,
        uint dwIoControlCode,
        byte[]? lpInBuffer,
        uint nInBufferSize,
        byte[]? lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern uint GetLogicalDrives();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern uint GetDriveTypeW(string lpRootPathName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool GetVolumeInformationW(
        string lpRootPathName,
        StringBuilder lpVolumeNameBuffer,
        uint nVolumeNameSize,
        IntPtr lpVolumeSerialNumber,
        IntPtr lpMaximumComponentLength,
        IntPtr lpFileSystemFlags,
        StringBuilder lpFileSystemNameBuffer,
        uint nFileSystemNameSize);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool GetVolumeNameForVolumeMountPointW(
        string lpszVolumeMountPoint,
        StringBuilder lpszVolumeName,
        uint cchBufferLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);
}

/// <summary>Helper for opening a volume device handle with a shared-mode that allows the FSCTL ladder.</summary>
internal static class VolumeHandle
{
    /// <summary>Opens "\\.\X:" (or any device path) for the device-control calls.</summary>
    public static IntPtr Open(string devicePath, bool forWrite = false)
    {
        uint access = GENERIC_READ_ | (forWrite ? GENERIC_WRITE_ : 0);
        return Kernel32.CreateFile(
            devicePath,
            access,
            Kernel32.FILE_SHARE_READ | Kernel32.FILE_SHARE_WRITE,
            IntPtr.Zero,
            Kernel32.OPEN_EXISTING,
            Kernel32.FILE_ATTRIBUTE_NORMAL,
            IntPtr.Zero);
    }

    private const uint GENERIC_READ_ = 0x80000000;
    private const uint GENERIC_WRITE_ = 0x40000000;

    /// <summary>Runs a DeviceIoControl and returns the last Win32 error on failure.</summary>
    public static bool IoControl(IntPtr handle, uint control, byte[]? inBuf, byte[]? outBuf, out int win32Error)
    {
        win32Error = Kernel32.ERROR_SUCCESS;
        if (!Kernel32.DeviceIoControl(
                handle, control,
                inBuf, inBuf is null ? 0 : (uint)inBuf.Length,
                outBuf, outBuf is null ? 0 : (uint)outBuf.Length,
                out uint returned, IntPtr.Zero))
        {
            win32Error = Marshal.GetLastWin32Error();
            return false;
        }
        return true;
    }
}