using System.Runtime.InteropServices;

namespace HardDriveUnmounter.Core.Interop;

/// <summary>STORAGE_PROPERTY_QUERY — input for IOCTL_STORAGE_QUERY_PROPERTY.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct STORAGE_PROPERTY_QUERY
{
    public uint PropertyId;   // StorageDeviceProperty = 0
    public uint QueryType;    // PropertyStandardQuery = 0
    public byte AdditionalParameters; // unused
}

/// <summary>STORAGE_DEVICE_DESCRIPTOR — output for the device-property query.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct STORAGE_DEVICE_DESCRIPTOR
{
    public uint Version;
    public uint Size;
    public byte DeviceType;
    public byte DeviceTypeModifier;
    [MarshalAs(UnmanagedType.U1)]
    public bool RemovableMedia;
    [MarshalAs(UnmanagedType.U1)]
    public bool CommandQueueing;
    public uint VendorIdOffset;
    public uint ProductIdOffset;
    public uint ProductRevisionOffset;
    public uint SerialNumberOffset;
    public int BusType;       // STORAGE_BUS_TYPE
    public uint RawPropertiesLength;
    // RawDeviceProperties[1] follows; not needed.
}

/// <summary>STORAGE_DEVICE_NUMBER — output of IOCTL_STORAGE_GET_DEVICE_NUMBER.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct STORAGE_DEVICE_NUMBER
{
    public int DeviceType;
    public int DeviceNumber;
    public int PartitionNumber;
}