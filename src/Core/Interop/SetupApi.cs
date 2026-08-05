using System.Runtime.InteropServices;
using System.Text;

namespace HardDriveUnmounter.Core.Interop;

/// <summary>setupapi.dll device-installation surface.</summary>
internal static partial class SetupApi
{
    internal static readonly Guid GuidDevClassDiskDrive = new("4d36e967-e325-11ce-bfc1-08002be10318");
    internal static readonly Guid GuidDevClassVolume = new("71a27cdd-812a-11d0-bec7-08002be2092f");
    internal static readonly Guid GuidDevInterfaceDisk = new("53f56307-b6bf-11d0-94f2-00a0c91efb8b"); // GUID_DEVINTERFACE_DISK

    // Flags for SetupDiGetClassDevs
    internal const uint DIGCF_PRESENT = 0x00000002;
    internal const uint DIGCF_ALLCLASSES = 0x00000004;
    internal const uint DIGCF_DEVICEINTERFACE = 0x00000010;

    // Registry property ids
    internal const uint SPDRP_DEVICEDESC = 0x00000000;
    internal const uint SPDRP_PHYSICAL_DEVICE_OBJECT_NAME = 0x0000000E;
    internal const uint SPDRP_INSTANCE_ID = 0x00000006; // not used via registry property for devnodes

    // Install function ids
    internal const uint DIF_PROPERTYCHANGE = 0x00000012;

    // State changes (DCM_*)
    internal const uint DCM_QUERY_REMOVE_DEVICE = 0x00000004;
    internal const uint DCM_REMOVE_DEVICE = 0x00000008;

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr SetupDiGetClassDevsW(
        ref Guid classGuid,
        string? enumerator,
        IntPtr hwndParent,
        uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    internal static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("setupapi.dll", SetLastError = true)]
    internal static extern bool SetupDiEnumDeviceInfo(
        IntPtr deviceInfoSet,
        uint memberIndex,
        ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool SetupDiGetDeviceRegistryPropertyW(
        IntPtr deviceInfoSet,
        ref SP_DEVINFO_DATA deviceInfoData,
        uint property,
        out uint propertyRegDataType,
        byte[]? propertyBuffer,
        uint propertyBufferSize,
        out uint requiredSize);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool SetupDiGetDeviceInstanceIdW(
        IntPtr deviceInfoSet,
        ref SP_DEVINFO_DATA deviceInfoData,
        StringBuilder deviceInstanceId,
        uint deviceInstanceIdSize,
        out uint requiredSize);

    [DllImport("setupapi.dll", SetLastError = true)]
    internal static extern bool SetupDiEnumDeviceInterfaces(
        IntPtr deviceInfoSet,
        IntPtr deviceInfoData,
        ref Guid interfaceClassGuid,
        uint memberIndex,
        ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool SetupDiGetDeviceInterfaceDetailW(
        IntPtr deviceInfoSet,
        ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData,
        byte[]? deviceInterfaceDetailData,
        uint deviceInterfaceDetailDataSize,
        out uint requiredSize,
        IntPtr deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    internal static extern bool SetupDiSetClassInstallParamsW(
        IntPtr deviceInfoSet,
        ref SP_DEVINFO_DATA deviceInfoData,
        ref SP_CLASSINSTALL_HEADER classInstallParams,
        uint classInstallParamsSize);

    [DllImport("setupapi.dll", SetLastError = true)]
    internal static extern bool SetupDiCallClassInstaller(
        uint installFunction,
        IntPtr deviceInfoSet,
        ref SP_DEVINFO_DATA deviceInfoData);
}

/// <summary>cfgmgr32.dll configuration-manager surface for tree-walking and ejecting.</summary>
internal static partial class CfgMgr
{
    // CONFIGRET
    internal const uint CR_SUCCESS = 0x00000000;
    internal const uint CR_BUFFER_SMALL = 0x00000015;
    internal const uint CR_INVALID_DEVINST = 0x0000000D;
    internal const uint CR_REMOVE_VETOED = 0x00000016;

    // PNP_VETO_TYPE
    internal const uint PNP_VetoOutstandingOpen = 0x00000005;
    internal const uint PNP_VetoInUse = 0x0000000C;

    [DllImport("cfgmgr32.dll", SetLastError = true)]
    internal static extern uint CM_Get_Parent(
        out uint pdnDevInst,
        uint dnDevInst,
        uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    internal static extern uint CM_Get_Device_IDW(
        uint dnDevInst,
        StringBuilder buffer,
        uint bufferLen,
        uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    internal static extern uint CM_Request_Device_EjectW(
        uint dnDevInst,
        out uint pVetoType,
        StringBuilder pszVetoName,
        uint ulNameLength,
        uint ulFlags);
}

/// <summary>SP_DEVINFO_DATA — a device in a device-info-set. Layout matches the SDK header.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SP_DEVINFO_DATA
{
    public uint cbSize;
    public Guid ClassGuid;
    public uint DevInst;
    public IntPtr Reserved;

    public static SP_DEVINFO_DATA New() => new() { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
}

/// <summary>SP_DEVICE_INTERFACE_DATA — an enumerated device interface. Layout matches the SDK header.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SP_DEVICE_INTERFACE_DATA
{
    public uint cbSize;
    public Guid InterfaceClassGuid;
    public uint Flags;
    public IntPtr Reserved;

    public static SP_DEVICE_INTERFACE_DATA New() => new() { cbSize = (uint)Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
}

/// <summary>SP_CLASSINSTALL_HEADER — prefix of every class-install parameter block.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SP_CLASSINSTALL_HEADER
{
    public uint cbSize;
    public uint InstallFunction;

    public static SP_CLASSINSTALL_HEADER New(uint installFunction) =>
        new() { cbSize = (uint)Marshal.SizeOf<SP_CLASSINSTALL_HEADER>(), InstallFunction = installFunction };
}

/// <summary>SP_PROPCHANGE_PARAMS — parameter block for DIF_PROPERTYCHANGE.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SP_PROPCHANGE_PARAMS
{
    public SP_CLASSINSTALL_HEADER ClassInstallHeader;
    public uint StateChange;
    public uint Scope;
    public uint HwProfile;

    public static SP_PROPCHANGE_PARAMS New(uint installFunction, uint stateChange) =>
        new()
        {
            ClassInstallHeader = SP_CLASSINSTALL_HEADER.New(installFunction),
            StateChange = stateChange,
            Scope = 0,
            HwProfile = 0,
        };
}