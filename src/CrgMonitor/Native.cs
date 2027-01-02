using System.Runtime.InteropServices;

namespace CrgMonitor;

[StructLayout(LayoutKind.Sequential)]
internal record struct Rect(int Left, int Top, int Right, int Bottom)
{
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
    public readonly bool Contains(Point point) => point.X >= Left && point.X < Right && point.Y >= Top && point.Y < Bottom;
}

[StructLayout(LayoutKind.Sequential)]
internal record struct Point(int X, int Y);

[StructLayout(LayoutKind.Sequential)]
internal record struct Size(int Width, int Height);

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WndClass
{
    public uint Style;
    public delegate* unmanaged<nint, uint, nint, nint, nint> WndProc;
    public int ClsExtra, WndExtra;
    public nint Instance, Icon, Cursor, Background;
    public char* MenuName, ClassName;
}

[StructLayout(LayoutKind.Sequential)]
internal struct Msg
{
    public nint Hwnd;
    public uint Message;
    public nint WParam, LParam;
    public uint Time;
    public Point Point;
    public uint Private;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MenuItemInfo
{
    public int Size;
    public uint Mask, Type, State, Id;
    public nint Submenu, Checked, Unchecked, Data, Text;
    public uint Length;
    public nint Bitmap;
}

/// <summary>A place that a menu must not cover.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MenuLimits
{
    public int Size;
    public Rect Exclude;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MonitorInfo
{
    public int Size;
    public Rect Monitor, Work;
    public uint Flags;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct MonitorInfoEx
{
    public MonitorInfo Info;
    public fixed char Device[32];
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct DisplayDevice
{
    public int Size;
    public fixed char Name[32], Text[128];
    public uint Flags;
    public fixed char Id[128], Key[128];
}

[StructLayout(LayoutKind.Sequential)]
internal struct BitmapInfoHeader
{
    public int Size, Width, Height;
    public ushort Planes, BitCount;
    public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant, Colors;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct TextMetric
{
    public int Height, Ascent, Descent, InternalLeading, ExternalLeading, AveCharWidth, MaxCharWidth, Weight, Overhang, AspectX, AspectY;
    public fixed char Characters[4];
    public fixed byte Flags[8];
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal record struct BlendFunction(byte Op, byte Flags, byte SourceConstantAlpha, byte AlphaFormat);

[StructLayout(LayoutKind.Sequential)]
internal struct MemoryStatusEx
{
    public int Length;
    public uint MemoryLoad;
    public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3dAdapterInfo
{
    public uint Handle;
    public uint LuidLow;
    public int LuidHigh;
    public uint SourceCount;
    public int PreciseRegions;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct D3dEnumAdapters
{
    public uint Count;
    public D3dAdapterInfo* Adapters;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct D3dQueryAdapterInfo
{
    public uint Handle;
    public int Type;
    public void* Data;
    public int DataSize;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3dSegmentSize
{
    public ulong DedicatedVideo, DedicatedSystem, SharedSystem;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3dPerfData
{
    public uint PhysicalAdapterIndex;
    public ulong MemoryFrequency, MaxMemoryFrequency, MaxMemoryFrequencyOc, MemoryBandwidth, PcieBandwidth;
    public uint FanRpm, Power, TemperatureDeciCelsius;
    public byte PowerStateOverride;
}

[StructLayout(LayoutKind.Sequential)]
internal record struct InitCommonControls(int Size, uint Classes);

[StructLayout(LayoutKind.Sequential)]
internal struct SecurityAttributes
{
    public int Length;
    public nint Descriptor;
    public int Inherit;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ShellExecuteInfo
{
    public int Size;
    public uint Mask;
    public nint Owner;
    public char* Verb, File, Parameters, Folder;
    public int Show;
    public nint Instance, IdList, Class, ClassKey;
    public uint HotKey;
    public nint Icon, Process;
}

[StructLayout(LayoutKind.Sequential)]
internal struct StartupInfo
{
    public int Size;
    public nint Reserved, Desktop, Title;
    public int X, Y, Width, Height, CharactersX, CharactersY, FillAttribute, Flags;
    public short ShowWindow, ReservedLength;
    public nint ReservedData, Input, Output, Error;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ProcessInfo
{
    public nint Process, Thread;
    public uint ProcessId, ThreadId;
}

internal static unsafe partial class Native
{
    public const uint WM_DESTROY = 0x2, WM_CLOSE = 0x10, WM_SETTINGCHANGE = 0x1A, WM_MOUSEACTIVATE = 0x21,
        WM_DISPLAYCHANGE = 0x7E, WM_INITDIALOG = 0x110, WM_KEYDOWN = 0x100, WM_COMMAND = 0x111, WM_TIMER = 0x113, WM_MENUSELECT = 0x11F, MN_GETHMENU = 0x1E1, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_LBUTTONDBLCLK = 0x203, WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205, WM_RBUTTONDBLCLK = 0x206, WM_CAPTURECHANGED = 0x215, WM_POWERBROADCAST = 0x218, WM_APP = 0x8000;
    public const int PBT_APMRESUMEAUTOMATIC = 0x12, MA_NOACTIVATE = 3;
    public const uint WS_POPUP = 0x80000000, WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;
    public const uint WS_CAPTION = 0xC00000;
    public const int GWL_STYLE = -16, SW_HIDE = 0, SW_SHOWNOACTIVATE = 4;
    public const uint GW_HWNDPREV = 3, DWMWA_CLOAKED = 14, SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
    public const nint HWND_TOPMOST = -1;
    public const uint ULW_ALPHA = 2;
    public const uint MF_STRING = 0, MF_GRAYED = 0x1, MF_CHECKED = 0x8, MF_POPUP = 0x10, MF_SEPARATOR = 0x800, MFT_RADIOCHECK = 0x200, MF_BYPOSITION = 0x400, MF_HILITE = 0x80, MIIM_STATE = 0x1;
    public const int COLOR_MENUTEXT = 7, COLOR_GRAYTEXT = 17, IDC_ARROW = 32512, IDC_HAND = 32649;
    public const int WH_MSGFILTER = -1, MSGF_MENU = 2, VK_RETURN = 0x0D;
    public const uint MB_YESNO = 4, MB_ICONQUESTION = 0x20, MB_ICONWARNING = 0x30, MB_ICONINFORMATION = 0x40, MB_SETFOREGROUND = 0x10000, INFINITE = uint.MaxValue, ASFW_ANY = uint.MaxValue;
    public const int IDYES = 6;
    public const uint TPM_BOTTOMALIGN = 0x20, TPM_VERTICAL = 0x40, TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 0x2;

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindWindowW(string? className, string? title);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindWindowExW(nint parent, nint after, string? className, string? title);
    [LibraryImport("user32")]
    public static partial ushort RegisterClassW(in WndClass wndClass);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnregisterClassW(string className, nint instance);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowExW(uint exStyle, string className, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [LibraryImport("user32")]
    public static partial nint DefWindowProcW(nint hwnd, uint message, nint wParam, nint lParam);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyWindow(nint hwnd);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindow(nint hwnd);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(nint hwnd);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShowWindow(nint hwnd, int command);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(nint hwnd, out Rect rect);
    [LibraryImport("user32")]
    public static partial nint GetWindow(nint hwnd, uint command);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int width, int height, uint flags);
    [LibraryImport("user32")]
    public static partial uint GetDpiForWindow(nint hwnd);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsZoomed(nint hwnd);
    [LibraryImport("user32")]
    public static partial uint GetWindowLongW(nint hwnd, int index);
    [LibraryImport("user32")]
    public static partial nint GetForegroundWindow();
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(nint hwnd);
    [LibraryImport("user32")]
    public static partial uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [LibraryImport("user32")]
    public static partial int GetClassNameW(nint hwnd, char* buffer, int length);
    [LibraryImport("user32")]
    public static partial nint MonitorFromWindow(nint hwnd, uint flags);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfoW(nint monitor, MonitorInfoEx* info);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumDisplayMonitors(nint dc, nint clip, delegate* unmanaged<nint, nint, Rect*, nint*, int> callback, nint* parameter);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumDisplayDevicesW(string device, uint index, DisplayDevice* found, uint flags);
    /// <summary>Zero when it succeeds.</summary>
    [LibraryImport("dwmapi")]
    public static partial int DwmGetWindowAttribute(nint hwnd, uint attribute, int* value, int size);
    /// <summary>Zero when it succeeds.</summary>
    [LibraryImport("shcore")]
    public static partial int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);
    [LibraryImport("user32")]
    public static partial nint SetCapture(nint hwnd);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ReleaseCapture();
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint RegisterWindowMessageW(string name);
    /// <summary>The window then gets the message SHELLHOOK when a program opens or closes a window.</summary>
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RegisterShellHookWindow(nint hwnd);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeregisterShellHookWindow(nint hwnd);
    [LibraryImport("user32")]
    public static partial nint RegisterSuspendResumeNotification(nint recipient, uint flags);
    [LibraryImport("user32")]
    public static partial nint SetTimer(nint hwnd, nint id, uint intervalMs, nint callback);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostMessageW(nint hwnd, uint message, nint wParam, nint lParam);
    [LibraryImport("user32")]
    public static partial nint SendMessageW(nint hwnd, uint message, nint wParam, nint lParam);
    [LibraryImport("user32")]
    public static partial nint WindowFromPoint(Point screen);
    [LibraryImport("user32")]
    public static partial void PostQuitMessage(int exitCode);
    [LibraryImport("user32")]
    public static partial int GetMessageW(out Msg message, nint hwnd, uint min, uint max);
    [LibraryImport("user32")]
    public static partial nint DispatchMessageW(in Msg message);
    [LibraryImport("user32")]
    public static partial nint LoadCursorW(nint instance, nint cursor);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetCursorPos(out Point point);
    [LibraryImport("user32")]
    public static partial nint CreatePopupMenu();
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AppendMenuW(nint menu, uint flags, nint id, string? text);
    [LibraryImport("user32")]
    public static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hwnd, nint parameters);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyMenu(nint menu);
    [LibraryImport("user32")]
    public static partial int MenuItemFromPoint(nint hwnd, nint menu, Point screen);
    [LibraryImport("user32")]
    public static partial int GetMenuItemCount(nint menu);
    [LibraryImport("user32")]
    public static partial nint GetSubMenu(nint menu, int position);
    /// <summary>The command of an item, -1 when it opens a submenu.</summary>
    [LibraryImport("user32")]
    public static partial int GetMenuItemID(nint menu, int position);
    [LibraryImport("user32")]
    public static partial uint GetMenuState(nint menu, int item, uint flags);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMenuItemInfoW(nint menu, int item, [MarshalAs(UnmanagedType.Bool)] bool byPosition, ref MenuItemInfo info);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetMenuItemInfoW(nint menu, int item, [MarshalAs(UnmanagedType.Bool)] bool byPosition, in MenuItemInfo info);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ModifyMenuW(nint menu, int item, uint flags, nint id, string? text);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMenuItemRect(nint hwnd, nint menu, int item, out Rect rect);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetMenuItemBitmaps(nint menu, int item, uint flags, nint uncheckedBitmap, nint checkedBitmap);
    [LibraryImport("user32")]
    public static partial uint GetSysColor(int index);
    [LibraryImport("user32")]
    public static partial nint SetCursor(nint cursor);
    [LibraryImport("user32")]
    public static partial nint SetWindowsHookExW(int kind, delegate* unmanaged<int, nint, nint, nint> procedure, nint module, uint thread);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnhookWindowsHookEx(nint hook);
    [LibraryImport("user32")]
    public static partial nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UpdateLayeredWindow(nint hwnd, nint screenDc, in Point position, in Size size, nint sourceDc, in Point sourcePosition, uint colorKey, in BlendFunction blend, uint flags);

    [LibraryImport("comctl32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool InitCommonControlsEx(in InitCommonControls controls);
    [LibraryImport("user32")]
    public static partial nint DialogBoxIndirectParamW(nint instance, byte* template, nint owner, delegate* unmanaged<nint, uint, nint, nint, nint> procedure, nint parameter);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EndDialog(nint dialog, nint result);
    [LibraryImport("user32")]
    public static partial nint GetDlgItem(nint dialog, int id);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetDlgItemTextW(nint dialog, int id, string text);
    [LibraryImport("user32")]
    public static partial uint GetDlgItemTextW(nint dialog, int id, char* buffer, int length);
    [LibraryImport("user32")]
    public static partial nint SendDlgItemMessageW(nint dialog, int id, uint message, nint wParam, nint lParam);
    [LibraryImport("user32")]
    public static partial nint SetFocus(nint hwnd);
    /// <summary>The window the owner opened last, or the owner itself.</summary>
    [LibraryImport("user32")]
    public static partial nint GetLastActivePopup(nint owner);

    public const uint CF_UNICODETEXT = 13, GMEM_MOVEABLE = 0x2;
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool OpenClipboard(nint owner);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EmptyClipboard();
    /// <summary>On success the clipboard owns the memory.</summary>
    [LibraryImport("user32")]
    public static partial nint SetClipboardData(uint format, nint memory);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseClipboard();
    [LibraryImport("kernel32")]
    public static partial nint GlobalAlloc(uint flags, nuint bytes);
    [LibraryImport("kernel32")]
    public static partial void* GlobalLock(nint memory);
    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GlobalUnlock(nint memory);
    [LibraryImport("kernel32")]
    public static partial nint GlobalFree(nint memory);

    [LibraryImport("gdi32")]
    public static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteDC(nint dc);
    [LibraryImport("gdi32")]
    public static partial nint CreateDIBSection(nint dc, in BitmapInfoHeader info, uint usage, out uint* bits, nint section, uint offset);
    [LibraryImport("gdi32")]
    public static partial nint GetCurrentObject(nint dc, uint type);
    [LibraryImport("gdi32")]
    public static partial nint SelectObject(nint dc, nint handle);
    [LibraryImport("gdi32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteObject(nint handle);
    [LibraryImport("gdi32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string face);
    [LibraryImport("gdi32")]
    public static partial uint SetTextColor(nint dc, uint color);
    [LibraryImport("gdi32")]
    public static partial int SetBkMode(nint dc, int mode);
    [LibraryImport("gdi32", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool TextOutW(nint dc, int x, int y, string text, int length);
    [LibraryImport("gdi32", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetTextExtentPoint32W(nint dc, string text, int length, out Size size);
    [LibraryImport("gdi32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetTextMetricsW(nint dc, out TextMetric metric);
    [LibraryImport("gdi32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GdiFlush();

    [LibraryImport("gdi32")]
    public static partial int D3DKMTEnumAdapters2(ref D3dEnumAdapters adapters);
    [LibraryImport("gdi32")]
    public static partial int D3DKMTQueryAdapterInfo(in D3dQueryAdapterInfo query);
    [LibraryImport("gdi32")]
    public static partial int D3DKMTCloseAdapter(in uint handle);
    [LibraryImport("gdi32")]
    public static partial int D3DKMTQueryStatistics(byte* query);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GlobalMemoryStatusEx(ref MemoryStatusEx status);
    /// <summary>With a null buffer returns the size the table needs.</summary>
    [LibraryImport("kernel32")]
    public static partial uint GetSystemFirmwareTable(uint provider, uint tableId, byte* buffer, uint size);
    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint OpenFileMappingW(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, string name);
    [LibraryImport("kernel32")]
    public static partial byte* MapViewOfFile(nint mapping, uint access, uint offsetHigh, uint offsetLow, nuint size);
    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnmapViewOfFile(byte* view);
    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeviceIoControl(nint device, uint code, void* input, int inputSize, void* output, int outputSize, out int returned, nint overlapped);
    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);
    /// <summary>Returns a handle of the new process that has to be closed, or zero.</summary>
    /// <param name="path">A full path, so that Windows does not look for the program anywhere else.</param>
    /// <param name="folder">Where the program works, by default where this one does.</param>
    public static nint StartProcess(string path, string arguments, string? folder = null)
    {
        const uint NoConsoleWindow = 0x08000000;
        var startup = new StartupInfo { Size = sizeof(StartupInfo) };
        ProcessInfo created;
        fixed (char* commandLine = $"\"{path}\" {arguments}\0".ToCharArray()) // Windows may write into it.
            if (!CreateProcessW(path, commandLine, 0, 0, false, NoConsoleWindow, 0, folder, startup, out created)) return 0;
        CloseHandle(created.Thread);
        return created.Process;
    }

    /// <summary>
    /// Starts a program with administrator rights and without a window. Windows asks the user first, so it can take minutes.
    /// Returns a handle that has to be closed, or zero when the user refused. Throws when the program cannot be started.
    /// </summary>
    public static nint StartElevated(string path, string arguments)
    {
        const uint KeepProcess = 0x40, NoAsync = 0x100, NoErrorWindow = 0x400;
        const int Cancelled = 1223;
        AllowSetForegroundWindow(ASFW_ANY); // so that the question does not hide behind other windows
        fixed (char* verb = "runas", file = path, parameters = arguments, folder = Environment.SystemDirectory)
        {
            var info = new ShellExecuteInfo { Size = sizeof(ShellExecuteInfo), Mask = KeepProcess | NoAsync | NoErrorWindow, Verb = verb, File = file, Parameters = parameters, Folder = folder };
            if (ShellExecuteExW(ref info)) return info.Process;
        }
        int error = Marshal.GetLastPInvokeError();
        return error == Cancelled ? 0 : throw new IOException($"{Path.GetFileName(path)} cannot be started, error {error}.");
    }

    /// <summary>
    /// Creates a mutex that this thread owns. A program with administrator rights can wait for it, also when they come from another account.
    /// </summary>
    public static nint CreateOwnedMutex(string name)
    {
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW("D:(A;;GA;;;OW)(A;;GA;;;BA)", 1, out nint descriptor, 0)) return 0;
        try { return CreateMutexW(new() { Length = sizeof(SecurityAttributes), Descriptor = descriptor }, true, name); }
        finally { LocalFree(descriptor); }
    }

    [LibraryImport("shell32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShellExecuteExW(ref ShellExecuteInfo info);
    [LibraryImport("advapi32", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string sddl, uint revision, out nint descriptor, nint size);
    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateMutexW(in SecurityAttributes security, [MarshalAs(UnmanagedType.Bool)] bool owned, string name);
    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ReleaseMutex(nint mutex);
    [LibraryImport("kernel32")]
    private static partial nint LocalFree(nint memory);

    public static bool HasExited(nint process, out uint code)
    {
        code = 1;
        if (WaitForSingleObject(process, 0) != 0) return false;
        GetExitCodeProcess(process, out code);
        return true;
    }

    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateProcessW(string path, char* commandLine, nint processSecurity, nint threadSecurity, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint flags, nint environment, string? folder, in StartupInfo startup, out ProcessInfo created);
    /// <summary>Unlike Environment.TickCount64 it counts also the time when the computer sleeps.</summary>
    [LibraryImport("kernel32")]
    public static partial long GetTickCount64();
    [LibraryImport("kernel32")]
    public static partial uint WaitForSingleObject(nint handle, uint milliseconds);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AllowSetForegroundWindow(uint process);
    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetExitCodeProcess(nint process, out uint code);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int MessageBoxW(nint owner, string text, string title, uint type);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetMenuDefaultItem(nint menu, int item, uint byPosition);
    [LibraryImport("kernel32")]
    public static partial uint GetCurrentThreadId();
    [LibraryImport("kernel32")]
    public static partial nint GetModuleHandleW(nint name);

    /// <summary>Opens a web page in the default browser of the user. False when Windows cannot.</summary>
    public static bool OpenInBrowser(string url)
    {
        const uint ApartmentThreaded = 0x2, DisableOle1Dde = 0x4;
        const int ShowNormal = 1;
        // The shell may hand the page over through COM, which the thread does not use otherwise.
        int com = CoInitializeEx(0, ApartmentThreaded | DisableOle1Dde);
        try { return ShellExecuteW(0, "open", url, null, null, ShowNormal) > 32; }
        finally { if (com >= 0) CoUninitialize(); }
    }

    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint ShellExecuteW(nint owner, string verb, string file, string? parameters, string? folder, int show);
    [LibraryImport("ole32")]
    private static partial int CoInitializeEx(nint reserved, uint flags);
    [LibraryImport("ole32")]
    private static partial void CoUninitialize();
}
