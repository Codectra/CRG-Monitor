using System.Runtime.InteropServices;

namespace CrgMonitor.TempService;

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ServiceTableEntry
{
    public char* Name;
    public delegate* unmanaged<uint, char**, void> Main;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ServiceStatus
{
    public uint Type, State, Accepted, Win32ExitCode, SpecificExitCode, CheckPoint, WaitHint;
}

[StructLayout(LayoutKind.Sequential)]
internal struct SecurityAttributes
{
    public int Length;
    public nint Descriptor;
    public int Inherit;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PowerSubscription
{
    public delegate* unmanaged<nint, uint, nint, uint> Callback;
    public nint Context;
}

internal static unsafe partial class ServiceNative
{
    public const uint ServiceWin32OwnProcess = 0x10, Stopped = 1, Running = 4;
    public const uint AcceptStop = 1, AcceptShutdown = 4, AcceptPowerEvent = 0x40;
    public const uint ControlStop = 1, ControlInterrogate = 4, ControlShutdown = 5, ControlPowerEvent = 0xD;
    public const uint ResumeAutomatic = 0x12, PageReadWrite = 4, FileMapWrite = 2, WaitObject0 = 0, WaitAbandoned = 0x80, DeviceNotifyCallback = 2;

    [LibraryImport("advapi32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool StartServiceCtrlDispatcherW(ServiceTableEntry* table);
    [LibraryImport("advapi32", SetLastError = true)]
    public static partial nint RegisterServiceCtrlHandlerExW(char* name, delegate* unmanaged<uint, uint, nint, nint, uint> handler, nint context);
    [LibraryImport("advapi32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetServiceStatus(nint service, in ServiceStatus status);
    [LibraryImport("advapi32", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string sddl, uint revision, out nint descriptor, nint size);

    [LibraryImport("kernel32", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFileMappingW(nint file, in SecurityAttributes security, uint protect, uint sizeHigh, uint sizeLow, string name);
    [LibraryImport("kernel32", SetLastError = true)]
    public static partial byte* MapViewOfFile(nint mapping, uint access, uint offsetHigh, uint offsetLow, nuint size);
    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnmapViewOfFile(byte* view);
    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);
    [LibraryImport("kernel32", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateMutexW(in SecurityAttributes security, [MarshalAs(UnmanagedType.Bool)] bool owned, string name);
    [LibraryImport("kernel32")]
    public static partial uint WaitForSingleObject(nint handle, uint milliseconds);
    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ReleaseMutex(nint mutex);
    [LibraryImport("kernel32")]
    public static partial nint LocalFree(nint memory);
    [LibraryImport("powrprof")]
    public static partial uint PowerRegisterSuspendResumeNotification(uint flags, in PowerSubscription recipient, out nint registration);
    [LibraryImport("powrprof")]
    public static partial uint PowerUnregisterSuspendResumeNotification(nint registration);

    /// <summary>Runs an action with security attributes built from an SDDL string.</summary>
    public static nint WithSecurity(string sddl, Func<SecurityAttributes, nint> create)
    {
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, 1, out nint descriptor, 0)) return 0;
        try { return create(new() { Length = sizeof(SecurityAttributes), Descriptor = descriptor }); }
        finally { LocalFree(descriptor); }
    }
}
