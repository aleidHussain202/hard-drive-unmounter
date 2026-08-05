using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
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
    private static readonly Regex Harddisk = new(@"Harddisk(\d+)", RegexOptions.Compiled);

    /// <summary>Finds the diskdrive devnode matching <paramref name="diskNumber"/> and its ejectable ancestor.</summary>
    public static EjectTarget? Find(int diskNumber)
    {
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
            if (!TryReadRegistryProp(set, ref data, SetupApi.SPDRP_PHYSICAL_DEVICE_OBJECT_NAME, out string pdo))
                continue;
            var m = Harddisk.Match(pdo);
            if (m.Success && int.Parse(m.Groups[1].Value) == diskNumber)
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

        var diskData = data; // keep the matched record
        uint ejectable = FindEjectableAncestor(diskData.DevInst);
        return new EjectTarget(diskData.DevInst, set, diskData, ejectable);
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

    private static bool TryReadRegistryProp(
        IntPtr set, ref SP_DEVINFO_DATA data, uint property, out string value)
    {
        value = string.Empty;
        uint required = 0;
        if (!SetupApi.SetupDiGetDeviceRegistryPropertyW(set, ref data, property, out _, null, 0, out required))
            return false;
        byte[] buffer = new byte[required];
        if (!SetupApi.SetupDiGetDeviceRegistryPropertyW(set, ref data, property, out _, buffer, required, out _))
            return false;
        value = Encoding.Unicode.GetString(buffer).TrimEnd('\0');
        return true;
    }

    private static string GetDeviceId(uint devInst)
    {
        var sb = new StringBuilder(512);
        uint rc = CfgMgr.CM_Get_Device_IDW(devInst, sb, (uint)sb.Capacity, 0);
        return rc == CfgMgr.CR_SUCCESS ? sb.ToString() : string.Empty;
    }
}