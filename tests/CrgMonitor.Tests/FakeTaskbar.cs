using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using CrgMonitor;

/// <summary>
/// A pretend taskbar far outside of the screen. It has its own thread, like the real one has its own process.
/// The strip that belongs to it runs next to it, so the test never touches the real taskbar.
/// </summary>
internal sealed unsafe partial class FakeTaskbar : IDisposable
{
    /// <summary>Different in every process, so that tests running at the same time do not find each other.</summary>
    public static readonly string ClassName = "CrgMonitorTestTaskbar" + Environment.ProcessId;

    private const int Left = -20000, Top = -20000, Length = 3000, Height = 48;
    /// <summary>The Start button is at the start.</summary>
    public const int StartLength = 50;
    /// <summary>A button by the clock has such a class in Windows 11.</summary>
    private const string TrayButton = "SystemTray.TestButton";

    private readonly BlockingCollection<Action> _work = [];
    private readonly Thread _thread;
    private volatile uint _threadId;
    private nint _bar, _tray, _start, _other;
    private bool _side;

    static FakeTaskbar()
    {
        nint user32 = NativeLibrary.Load("user32.dll");
        foreach (string name in (string[])[ClassName, "TrayNotifyWnd"])
            fixed (char* className = name)
                Native.RegisterClassW(new WndClass
                {
                    WndProc = (delegate* unmanaged<nint, uint, nint, nint, nint>)NativeLibrary.GetExport(user32, "DefWindowProcW"),
                    Instance = Native.GetModuleHandleW(0),
                    ClassName = className,
                });
        WndClass button;
        Assert.NotEqual(0, GetClassInfoW(0, "Button", &button));
        button.Instance = Native.GetModuleHandleW(0);
        fixed (char* className = TrayButton)
        {
            button.ClassName = className;
            Native.RegisterClassW(button);
        }
    }

    /// <param name="ready">False for Explorer that has just started and has no buttons yet.</param>
    public FakeTaskbar(bool ready = true)
    {
        _thread = new(Run) { IsBackground = true };
        _thread.Start();
        SpinWait.SpinUntil(() => _threadId != 0);
        Create(ready: ready);
    }

    /// <summary>Where the icons next to the clock start. A strip next to them ends there.</summary>
    public Point TrayCorner { get; private set; }

    public int BarHeight { get; private set; }

    /// <param name="height">The width of a taskbar at a side of the screen.</param>
    /// <param name="side">At the left or the right edge of the screen.</param>
    /// <param name="ready">Whether the Start button is already there.</param>
    public void Create(int height = Height, bool side = false, bool ready = true) => Do(() =>
    {
        (_side, BarHeight) = (side, height);
        TrayCorner = At(2500);
        var (width, tall) = side ? (height, Length) : (Length, height);
        // Always on top, like the real one.
        _bar = Native.CreateWindowExW(Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST, ClassName, "", Native.WS_POPUP, Left, Top, width, tall, 0, 0, Native.GetModuleHandleW(0), 0);
        _tray = CreateChild("TrayNotifyWnd", 2500, 500);
        _start = ready ? CreateChild("Button", 0, StartLength) : 0;
        Native.ShowWindow(_bar, Native.SW_SHOWNOACTIVATE);
    });

    /// <summary>What the user does in the settings of Windows. Buttons stay as far from the start as they were.</summary>
    public void Turn(bool side, params (nint Window, int Start, int Length)[] buttons) => Do(() =>
    {
        _side = side;
        TrayCorner = At(2500);
        MoveWindow(_bar, Left, Top, side ? BarHeight : Length, side ? Length : BarHeight, false);
        Move(_tray, 2500, 500);
        if (_start != 0) Move(_start, 0, StartLength);
        foreach (var (window, start, length) in buttons) Move(window, start, length);
    });

    /// <summary>A place on the taskbar by its distance from the start.</summary>
    public Point At(int start) => _side ? new(Left, Top + start) : new(Left + start, Top);

    public void MoveTray(int start) => Do(() =>
    {
        TrayCorner = At(start);
        Move(_tray, start, Length - start);
    });

    /// <summary>Adds a button that an app or Windows itself has on the taskbar.</summary>
    /// <param name="byTheClock">One of the icons next to the clock in Windows 11.</param>
    public nint AddButton(int start, int length, bool byTheClock = false)
    {
        nint button = 0;
        Do(() => button = CreateChild(byTheClock ? TrayButton : "Button", start, length));
        return button;
    }

    public void MoveButton(nint button, int start, int length) => Do(() => Move(button, start, length));

    public void RemoveButton(nint button) => Do(() => Native.DestroyWindow(button));

    /// <summary>Puts the whole taskbar elsewhere, like when it hides itself.</summary>
    public void Shift(int x, int y) => Do(() => Native.SetWindowPos(_bar, 0, Left + x, Top + y, 0, 0, NoSize | NoOrder | Native.SWP_NOACTIVATE));

    private nint CreateChild(string className, int start, int length)
    {
        var (x, y, width, height) = Child(start, length);
        nint child = Native.CreateWindowExW(0, className, "", 0x50000000, x, y, width, height, _bar, 0, Native.GetModuleHandleW(0), 0); // child, visible
        Assert.NotEqual(0, child);
        return child;
    }

    private void Move(nint child, int start, int length)
    {
        var (x, y, width, height) = Child(start, length);
        MoveWindow(child, x, y, width, height, false);
    }

    private (int X, int Y, int Width, int Height) Child(int start, int length) => _side ? (0, start, BarHeight, length) : (start, 0, length, BarHeight);

    public nint Window => _bar;

    public void Show(bool visible) => Do(() => Native.ShowWindow(_bar, visible ? Native.SW_SHOWNOACTIVATE : Native.SW_HIDE));

    /// <summary>What Windows does when a video on the whole screen gets smaller: the taskbar goes back on top, over the strip.</summary>
    public void Cover(nint window) => Do(() => Native.SetWindowPos(window, _bar, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE));

    /// <summary>True when the window is in front of the taskbar.</summary>
    public bool IsBehind(nint window)
    {
        for (nint above = Native.GetWindow(_bar, Native.GW_HWNDPREV); above != 0; above = Native.GetWindow(above, Native.GW_HWNDPREV))
            if (above == window) return true;
        return false;
    }

    /// <summary>What happens when Explorer crashes.</summary>
    public void Destroy() => Do(() => Native.DestroyWindow(_bar));

    /// <summary>A window of another program that gets in front, for example the browser where the user pastes the report.</summary>
    public nint OpenOtherProgram()
    {
        const int show = 5;
        Do(() =>
        {
            _other = Native.CreateWindowExW(0, ClassName, "", Native.WS_POPUP, Left, Top + 100, 800, 600, 0, 0, Native.GetModuleHandleW(0), 0);
            Native.ShowWindow(_other, show);
            Native.SetForegroundWindow(_other);
        });
        return _other;
    }

    public void Dispose()
    {
        if (_other != 0) Do(() => Native.DestroyWindow(_other));
        Destroy();
        _work.CompleteAdding();
        PostThreadMessageW(_threadId, 0, 0, 0);
        _thread.Join();
    }

    private void Do(Action action)
    {
        using var done = new ManualResetEventSlim();
        _work.Add(() => { action(); done.Set(); });
        PostThreadMessageW(_threadId, 0, 0, 0);
        Assert.True(done.Wait(5000));
    }

    /// <summary>Answers other programs at once, like Explorer. UI Automation asks a lot of questions.</summary>
    private void Run()
    {
        Msg message;
        PeekMessageW(&message, 0, 0, 0, 0); // From now on the thread can get messages.
        _threadId = Native.GetCurrentThreadId();
        while (!_work.IsCompleted)
        {
            while (_work.TryTake(out var action)) action();
            if (_work.IsCompleted || Native.GetMessageW(out message, 0, 0, 0) <= 0) return;
            Native.DispatchMessageW(message);
        }
    }

    private const uint NoSize = 0x1, NoOrder = 0x4;

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostThreadMessageW(uint thread, uint message, nint wParam, nint lParam);

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetClassInfoW(nint instance, string name, WndClass* definition);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessageW(Msg* message, nint hwnd, uint min, uint max, uint remove);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MoveWindow(nint hwnd, int x, int y, int width, int height, [MarshalAs(UnmanagedType.Bool)] bool repaint);
}

/// <summary>Pretend screens far outside of the real ones, so that a floating strip is never seen during the tests.</summary>
internal sealed class FakeScreens
{
    public static readonly Screen Main = new(0, "", new(-20000, -20000, -18080, -18920), new(-20000, -20000, -18080, -18968), 96);
    /// <summary>Right of the main one, with a scaling of 150 % and no taskbar.</summary>
    public static readonly Screen Second = new(0, @"\\.\DISPLAY9", new(-18080, -20000, -15520, -18560), new(-18080, -20000, -15520, -18560), 144);

    /// <summary>Changing it is like plugging a screen in or out.</summary>
    public volatile Screen[] All = [Main, Second];
}

/// <summary>A window of another program on a pretend screen. It has to be closed by the thread that opened it.</summary>
internal sealed unsafe partial class OtherWindow : IDisposable
{
    private const int Cloak = 13;

    public OtherWindow(Rect place)
    {
        Handle = Native.CreateWindowExW(Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE, "Static", "", Native.WS_POPUP, place.Left, place.Top, place.Width, place.Height, 0, 0, Native.GetModuleHandleW(0), 0);
        Assert.NotEqual(0, Handle);
        Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
    }

    public nint Handle { get; }

    public void PutBehind(OtherWindow other) =>
        Assert.True(Native.SetWindowPos(Handle, other.Handle, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE));

    /// <summary>What Windows does with the windows of another virtual desktop. They stay visible, only nobody sees them.</summary>
    public void MoveToAnotherDesktop(bool away)
    {
        int value = away ? 1 : 0;
        Assert.Equal(0, DwmSetWindowAttribute(Handle, Cloak, &value, sizeof(int)));
    }

    public void Dispose() => Native.DestroyWindow(Handle);

    [LibraryImport("dwmapi")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, int* value, int size);
}

/// <summary>The whole strip running on a thread of its own.</summary>
internal sealed unsafe partial class RunningStrip : IDisposable
{
    private readonly Thread _thread;
    private Exception? _failure;
    private readonly uint _threadId;

    /// <param name="updater">Without it the strip never looks for a new version.</param>
    /// <param name="activeWindow">The window the user works with, by default the real one.</param>
    public RunningStrip(AppSettings settings, Updater? updater = null, FakeScreens? screens = null, Func<nint>? activeWindow = null)
    {
        screens ??= new();
        // Without the number of the thread Windows would also search the windows of other programs.
        uint threadId = 0;
        using var started = new ManualResetEventSlim();
        _thread = new(() =>
        {
            threadId = Native.GetCurrentThreadId();
            started.Set();
            try { StripWindow.Run(settings, updater ?? new(_ => 0, () => null, Native.GetTickCount64()), FakeTaskbar.ClassName, () => screens.All, activeWindow); }
            catch (Exception e) { _failure = e; }
        }) { IsBackground = true };
        _thread.Start();
        started.Wait();
        _threadId = threadId;
        Assert.NotEqual(0u, _threadId);
        WaitUntil(() => Controller != 0 || _failure is not null);
        Assert.Null(_failure);
    }

    public nint Controller => Find(StripWindow.ControllerClass);

    /// <summary>Zero when there is no strip. The strip of the installed program belongs to another process and is never found.</summary>
    public nint Window => Find("CrgMonitorStrip");

    public bool IsRunning => _thread.IsAlive;

    public bool IsVisible => Window is not 0 and var strip && Native.IsWindowVisible(strip);

    public Rect Place => Native.GetWindowRect(Window, out var rect) ? rect : default;

    public void Post(uint message, nint wParam = 0) => Native.PostMessageW(Controller, message, wParam, 0);

    /// <summary>Sends a message and waits until the strip has handled it. After Post nobody knows when that is.</summary>
    public void Tell(uint message, nint wParam = 0)
    {
        bool answered = SendMessageTimeoutW(Controller, message, wParam, 0, 0, 5000, out _) != 0;
        Assert.True(answered, _failure?.ToString() ?? "The strip does not answer.");
    }

    /// <summary>Lets the strip look around now.</summary>
    public void Look() => Tell(Native.WM_TIMER);

    /// <summary>What the left mouse button does, with places on the screen. Every call waits until the strip has handled it.</summary>
    public void Press(Point at) => Mouse(Native.WM_LBUTTONDOWN, at, 1);

    public void MoveTo(Point at) => Mouse(Native.WM_MOUSEMOVE, at, 1);

    public void Release(Point at) => Mouse(Native.WM_LBUTTONUP, at, 0);

    private void Mouse(uint message, Point at, nint buttons)
    {
        var place = Place; // Windows tells the position from the corner of the window.
        nint position = (at.Y - place.Top) << 16 | (at.X - place.Left) & 0xFFFF;
        Assert.NotEqual(0, SendMessageTimeoutW(Window, message, buttons, position, 0, 5000, out _));
    }


    public void Close()
    {
        Post(Native.WM_CLOSE);
        Assert.True(_thread.Join(5000), "The strip did not end.");
        Assert.Null(_failure);
    }

    public void Dispose()
    {
        if (_thread.IsAlive && Controller != 0) Close();
    }

    public static nint Send(nint window, uint message)
    {
        Assert.NotEqual(0, SendMessageTimeoutW(window, message, 0, 0, 0, 5000, out nint result));
        return result;
    }

    public static void WaitUntil(Func<bool> condition, double seconds = 10)
    {
        var time = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(time.Elapsed.TotalSeconds < seconds, "Waited too long.");
            Thread.Sleep(10);
        }
    }

    public nint Find(string className) => Find(_threadId, className);

    /// <summary>A window of one thread of this process.</summary>
    public static nint Find(uint thread, string className)
    {
        Assert.NotEqual(0u, thread); // Zero would search the windows of all programs.
        s_wanted = className;
        s_found = 0;
        EnumThreadWindows(thread, &Check, 0);
        return s_found;
    }

    [ThreadStatic] private static string? s_wanted;
    [ThreadStatic] private static nint s_found;

    [UnmanagedCallersOnly]
    private static int Check(nint hwnd, nint parameter)
    {
        char* name = stackalloc char[64];
        int length = Native.GetClassNameW(hwnd, name, 64);
        if (!new ReadOnlySpan<char>(name, length).SequenceEqual(s_wanted)) return 1;
        s_found = hwnd;
        return 0;
    }

    [LibraryImport("user32")]
    private static partial int EnumThreadWindows(uint thread, delegate* unmanaged<nint, nint, int> callback, nint parameter);
    [LibraryImport("user32")]
    private static partial nint SendMessageTimeoutW(nint hwnd, uint message, nint wParam, nint lParam, uint flags, uint timeout, out nint result);
}
