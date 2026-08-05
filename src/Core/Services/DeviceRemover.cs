using System.Runtime.InteropServices;
using System.Text;
using HardDriveUnmounter.Core.Interop;

namespace HardDriveUnmounter.Core;

/// <summary>The devnodes a removal will operate on (internal to the Core).</summary>
internal sealed record EjectTarget(
    uint DiskDriveDevInst,
    IntPtr DeviceInfoSet,
    SP_DEVINFO_DATA DiskData,
    uint EjectableDevInst);

/// <summary>
/// Maps a disk number to its diskdrive devnode and the ejectable (USB/eSATA) ancestor,
/// then performs the physical device eject.
/// </summary>
internal static class DeviceRemover
{
    /// <summary>Finds the diskdrive devnode matching <paramref name="diskNumber"/> and its ejectable ancestor.</summary>
    public static EjectTarget? Find(int diskNumber)
    {
        // Resolve the target disk's devnode the robust way: enumerate each disk drive's device
        // interface and read the real disk number via IOCTL_STORAGE_GET_DEVICE_NUMBER. The old
        // approach matched "HarddiskN" in the PDO name, which is often absent (e.g. "\Device\00000xxx").
        uint diskDevInst = ResolveDiskDevInstByNumber(diskNumber);
        if (diskDevInst == 0)
            return null;

        // Build the class-based info set and locate the matched node inside it. Keeping the
        // class set means Eject()'s DIF_PROPERTYCHANGE fallback operates on a proper device set.
        var diskClass = SetupApi.GuidDevClassDiskDrive; // static readonly -> copy before ref
        var set = SetupApi.SetupDiGetClassDevsW(
            ref diskClass, null, IntPtr.Zero, SetupApi.DIGCF_PRESENT);
        if (set == Kernel32.INVALID_HANDLE_VALUE)
            return null;

        var data = SP_DEVINFO_DATA.New();
        uint index = 0;
        bool matched = false;
        while (SetupApi.SetupDiEnumDeviceInfo(set, index++, ref data))
        {
            if (data.DevInst == diskDevInst)
            {
                matched = true;
                break;
            }
        }

        if (!matched)
        {
            SetupApi.SetupDiDestroyDeviceInfoList(set);
            return null;
        }

        uint ejectable = FindEjectableAncestor(data.DevInst);
        return new EjectTarget(data.DevInst, set, data, ejectable);
    }

    /// <summary>Resolves a disk number to its diskdrive devnode via the disk device interfaces.</summary>
    private static uint ResolveDiskDevInstByNumber(int diskNumber)
    {
        var ifaceClass = SetupApi.GuidDevInterfaceDisk; // static readonly -> copy before ref
        var set = SetupApi.SetupDiGetClassDevsW(
            ref ifaceClass, null, IntPtr.Zero,
            SetupApi.DIGCF_PRESENT | SetupApi.DIGCF_DEVICEINTERFACE);
        if (set == Kernel32.INVALID_HANDLE_VALUE)
            return 0;

        var iface = SP_DEVICE_INTERFACE_DATA.New();
        uint index = 0;
        uint found = 0;
        while (SetupApi.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref ifaceClass, index++, ref iface))
        {
            if (!TryResolveDiskInterface(set, ref iface, out var diskData, out int resolvedNumber))
                continue;
            if (resolvedNumber == diskNumber)
            {
                found = diskData.DevInst;
                break;
            }
        }

        SetupApi.SetupDiDestroyDeviceInfoList(set);
        return found;
    }

    /// <summary>
    /// Resolves a disk device interface to its <see cref="SP_DEVINFO_DATA"/> and disk number by
    /// opening the interface path and querying <c>IOCTL_STORAGE_GET_DEVICE_NUMBER</c>.
    /// </summary>
    private static bool TryResolveDiskInterface(
        IntPtr set, ref SP_DEVICE_INTERFACE_DATA iface, out SP_DEVINFO_DATA devInfo, out int diskNumber)
    {
        devInfo = SP_DEVINFO_DATA.New();
        diskNumber = -1;

        uint required = 0;
        bool sized = SetupApi.SetupDiGetDeviceInterfaceDetailW(set, ref iface, null, 0, out required, IntPtr.Zero);
        if (!sized && required == 0)
            return false;

        // SP_DEVICE_INTERFACE_DETAIL_DATA_W: 4-byte cbSize followed directly by the DevicePath.
        byte[] buffer = new byte[required + 8];
        BitConverter.GetBytes(IntPtr.Size == 8 ? 8 : 6).CopyTo(buffer, 0);

        byte[] devInfoBytes = new byte[Marshal.SizeOf<SP_DEVINFO_DATA>()];
        BitConverter.GetBytes(devInfo.cbSize).CopyTo(devInfoBytes, 0);
        GCHandle devInfoHandle = GCHandle.Alloc(devInfoBytes, GCHandleType.Pinned);
        IntPtr devInfoPtr = devInfoHandle.AddrOfPinnedObject();
        try
        {
            if (!SetupApi.SetupDiGetDeviceInterfaceDetailW(set, ref iface, buffer, (uint)buffer.Length, out _, devInfoPtr))
                return false;
        }
        finally
        {
            devInfo = Marshal.PtrToStructure<SP_DEVINFO_DATA>(devInfoPtr);
            devInfoHandle.Free();
        }

        string path = Encoding.Unicode.GetString(buffer, 4, buffer.Length - 4).TrimEnd('\0');
        if (path.Length == 0)
            return false;

        IntPtr handle = Kernel32.CreateFile(
            path, 0 /* no rights required for the number query */,
            Kernel32.FILE_SHARE_READ | Kernel32.FILE_SHARE_WRITE,
            IntPtr.Zero, Kernel32.OPEN_EXISTING, Kernel32.FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);
        if (handle == Kernel32.INVALID_HANDLE_VALUE)
            return false;
        try
        {
            // STORAGE_DEVICE_NUMBER: DeviceType(int) DeviceNumber(int) PartitionNumber(int) = 12 bytes.
            byte[] outBuf = new byte[12];
            if (!Kernel32.DeviceIoControl(
                    handle, Kernel32.IOCTL_STORAGE_GET_DEVICE_NUMBER,
                    null, 0, outBuf, (uint)outBuf.Length, out _, IntPtr.Zero))
                return false;
            diskNumber = BitConverter.ToInt32(outBuf, 4);
            return true;
        }
        finally
        {
            Kernel32.CloseHandle(handle);
        }
    }

    /// <summary>Walks parents to find the USB/eSATA storage node that supports physical eject.</summary>
    private static uint FindEjectableAncestor(uint devInst)
    {
        uint cur = devInst;
        for (int guard = 0; guard < 16; guard++)
        {
            uint rc = CfgMgr.CM_Get_Parent(out uint parent, cur, 0);
            if (rc != CfgMgr.CR_SUCCESS || parent == 0)
                break;

            string id = GetDeviceId(parent);
            if (id.Contains("USBSTOR", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase))
                return parent;

            cur = parent;
        }
        return devInst; // no USB ancestor found — fall back to the diskdrive node itself
    }

    /// <summary>Physical ejection: CM_Request_Device_Eject, falling back to DIF_PROPERTYCHANGE DCM_REMOVE_DEVICE.</summary>
    public static EjectResult Eject(EjectTarget target)
    {
        var vetoName = new StringBuilder(256);
        uint rc = CfgMgr.CM_Request_Device_EjectW(
            target.EjectableDevInst, out uint vetoType, vetoName, (uint)vetoName.Capacity, 0);
        if (rc == CfgMgr.CR_SUCCESS)
            return EjectResult.Ok;

        if (rc == CfgMgr.CR_REMOVE_VETOED &&
            vetoType is CfgMgr.PNP_VetoInUse or CfgMgr.PNP_VetoOutstandingOpen)
            return EjectResult.DeviceInUse;

        // Fallback: hard-remove the diskdrive node via the class installer.
        var propChange = SP_PROPCHANGE_PARAMS.New(SetupApi.DIF_PROPERTYCHANGE, SetupApi.DCM_REMOVE_DEVICE);
        var diskData = target.DiskData; // record property -> copy before ref
        bool ok = SetupApi.SetupDiSetClassInstallParamsW(
                      target.DeviceInfoSet, ref diskData,
                      ref propChange.ClassInstallHeader, (uint)Marshal.SizeOf<SP_PROPCHANGE_PARAMS>())
                  && SetupApi.SetupDiCallClassInstaller(
                      SetupApi.DIF_PROPERTYCHANGE, target.DeviceInfoSet, ref diskData);
        return ok ? EjectResult.Ok : EjectResult.Failed;
    }

    /// <summary>Releases the device-info-set created by <see cref="Find"/>.</summary>
    public static void Release(EjectTarget target) =>
        SetupApi.SetupDiDestroyDeviceInfoList(target.DeviceInfoSet);

    private static string GetDeviceId(uint devInst)
    {
        var sb = new StringBuilder(512);
        uint rc = CfgMgr.CM_Get_Device_IDW(devInst, sb, (uint)sb.Capacity, 0);
        return rc == CfgMgr.CR_SUCCESS ? sb.ToString() : string.Empty;
    }
}