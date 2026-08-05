using System.Runtime.InteropServices;
using System.Text;

namespace HardDriveUnmounter.Core.Interop;

/// <summary>Restart Manager (rstrtmgr.dll) — finds processes using a given file/directory tree.</summary>
internal static partial class RestartManager
{
    internal const int ERROR_SUCCESS = 0;
    internal const int ERROR_MORE_DATA = 234;
    internal const int ERROR_SEM_TIMEOUT = 121;
    internal const int ERROR_BAD_ARGUMENTS = 160;
    internal const int ERROR_WRITE_FAULT = 29;

    // RM_APPLICATION_TYPE
    internal const uint RmUnknownApp = 0;
    internal const uint RmMainWindow = 1;
    internal const uint RmOtherWindow = 2;
    internal const uint RmService = 3;
    internal const uint RmExplorer = 4;
    internal const uint RmConsole = 5;
    internal const uint RmCritical = 1000;

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    internal static extern int RmStartSession(
        out uint pSessionHandle,
        uint dwSessionFlags,
        string strSessionKey);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    internal static extern int RmRegisterResources(
        uint dwSessionHandle,
        uint nFiles,
        string[] rgsFileNames,
        uint nApplications,
        IntPtr rgApplications,
        uint nServices,
        IntPtr rgsServiceNames);

    [DllImport("rstrtmgr.dll")]
    internal static extern int RmGetList(
        uint dwSessionHandle,
        out uint pnProcInfoNeeded,
        ref uint pnProcInfo,
        RM_PROCESS_INFO[]? rgAffectedApps,
        ref uint lpdwRebootReasons);

    [DllImport("rstrtmgr.dll")]
    internal static extern int RmEndSession(uint dwSessionHandle);
}

[StructLayout(LayoutKind.Sequential)]
internal struct SYSTEMTIME
{
    public ushort wYear;
    public ushort wMonth;
    public ushort wDayOfWeek;
    public ushort wDay;
    public ushort wHour;
    public ushort wMinute;
    public ushort wSecond;
    public ushort wMilliseconds;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RM_UNIQUE_PROCESS
{
    public uint dwProcessId;
    public SYSTEMTIME ProcessStartTime;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RM_PROCESS_INFO
{
    public RM_UNIQUE_PROCESS Process;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
    public string strAppName;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
    public string strServiceShortName;
    public uint ApplicationType;
    public uint AppStatus;
    public uint TSSessionId;
    [MarshalAs(UnmanagedType.Bool)]
    public bool bRestartable;
}