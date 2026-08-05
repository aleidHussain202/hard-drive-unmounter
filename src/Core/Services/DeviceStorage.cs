using System.Runtime.InteropServices;
using HardDriveUnmounter.Core.Interop;

namespace HardDriveUnmounter.Core;

/// <summary>Queries a volume/disk device handle for bus type, removability and device number.</summary>
internal static class DeviceInfo
{
    /// <summary>
    /// Queries IOCTL_STORAGE_QUERY_PROPERTY for the bus type and removable flag.
    /// Input is STORAGE_PROPERTY_QUERY{PropertyId=0, QueryType=0} — all zeros — so the in-buffer is a byte[8].
    /// Output fields are read at their fixed offsets in STORAGE_DEVICE_DESCRIPTOR (layout has no padding).
    /// </summary>
    public static (DriveBusType bus, bool removable) QueryBus(IntPtr volumeHandle)
    {
        byte[] inBuffer = new byte[Marshal.SizeOf<STORAGE_PROPERTY_QUERY>()];
        byte[] outBuffer = new byte[4096];
        bool ok = VolumeHandle.IoControl(volumeHandle, Kernel32.IOCTL_STORAGE_QUERY_PROPERTY, inBuffer, outBuffer, out _);
        if (!ok)
            return (DriveBusType.Unknown, false);

        bool removable = outBuffer[10] != 0;        // RemovableMedia (BOOLEAN)
        int busType = BitConverter.ToInt32(outBuffer, 28); // BusType (STORAGE_BUS_TYPE)
        return ((DriveBusType)busType, removable);
    }

    /// <summary>The disk number (0-based) of the volume owning this handle, or -1.</summary>
    public static int GetDeviceNumber(IntPtr volumeHandle)
    {
        byte[] outBuffer = new byte[Marshal.SizeOf<STORAGE_DEVICE_NUMBER>()];
        bool ok = VolumeHandle.IoControl(volumeHandle, Kernel32.IOCTL_STORAGE_GET_DEVICE_NUMBER, null, outBuffer, out _);
        if (!ok) return -1;
        return BitConverter.ToInt32(outBuffer, 4); // DeviceNumber
    }
}