using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CrgMonitor.Core;
using Microsoft.Win32;

namespace CrgMonitor;

/// <summary>
/// The strip between the buttons of the taskbar or floating on a screen. A hidden controller window receives timers and system messages.
/// On the taskbar the visible strip belongs to it, so it stays above it, and is recreated whenever Explorer restarts.
/// A floating strip belongs to nobody and the user can drag it.
/// </summary>
internal sealed unsafe class StripWindow
{
    public const string ControllerClass = "CrgMonitorController";
    private const string StripClass = "CrgMonitorStrip";
    private const uint SampleReady = Native.WM_APP + 1, ButtonsMoved = Native.WM_APP + 2;
    private const int PlacementIntervalMs = 500, HistoryLength = 240;
    /// <summary>How long a new strip waits to learn where the buttons are, so that it does not jump right after it appears.</summary>
    private const int FirstButtonsMs = 500;

    // In wParam of SHELLHOOK.
    private const int WindowCreated = 1, WindowDestroyed = 2;
    /// <summary>How far the mouse has to move before the strip does, at 100 % scaling. A hand shakes a bit during a click.</summary>
    private const int DragStart = 4;
    private const int LeftButton = 1; // in wParam of mouse messages

    private static StripWindow s_current = null!;

    private readonly AppSettings _settings;
    private readonly string _taskbarClass;
    private readonly Func<IReadOnlyList<Screen>> _screens;
    private readonly Func<nint> _activeWindow;
    private readonly StripRenderer _renderer = new();
    private readonly Dictionary<string, History> _histories = [];
    private readonly PortableTemperatures _temperatures = new();
    private readonly uint _taskbarCreated = Native.RegisterWindowMessageW("TaskbarCreated"), _shellHook = Native.RegisterWindowMessageW("SHELLHOOK");
    private readonly nint _controller;
    private readonly Sampler _sampler;
    private readonly TaskbarReader _taskbarReader;
    private readonly Updater _updater;

    private static readonly Snapshot Nothing = new(null, null, null, []);

    private Snapshot _snapshot = Nothing;
    private long _shownAt;
    private volatile Snapshot? _pending;
    private nint _strip, _owner;
    /// <summary>The app that covers the whole screen with a floating strip. Zero when there is none.</summary>
    private nint _covering;
    private Place _place;
    /// <summary>Where the mouse holds the strip, from its corner. Null when it does not.</summary>
    private Point? _grip;
    private bool _visible, _lightTheme, _asking, _dragged;
    /// <summary>The look that is highlighted in the open menu, so the strip shows it although nobody has chosen it yet. Zero when there is none.</summary>
    private int _tried;
    private readonly TaskbarPresence _presence = new();
    /// <summary>When a strip on the taskbar appears also without knowing its buttons.</summary>
    private long _showAt = Environment.TickCount64 + FirstButtonsMs;

    /// <param name="Space">The whole taskbar, or the free part of the screen of a floating strip.</param>
    /// <param name="Tray">The window with the icons next to the clock.</param>
    /// <param name="Buttons">Of the taskbar.</param>
    /// <param name="Spot">Where a floating strip is.</param>
    private readonly record struct Place(StripPlacement Placement, Rect Space, uint Dpi, Rect Tray = default, TaskbarButtons? Buttons = null, FloatingSpot Spot = default);

    private StripWindow(AppSettings settings, string taskbarClass, Updater updater, Func<IReadOnlyList<Screen>> screens, Func<nint> activeWindow)
    {
        s_current = this;
        (_settings, _taskbarClass, _updater, _screens, _activeWindow) = (settings, taskbarClass, updater, screens, activeWindow);
        _lightTheme = ReadLightTheme();
        nint instance = Native.GetModuleHandleW(0);
        RegisterClass(ControllerClass, instance, &ControllerProc);
        RegisterClass(StripClass, instance, &StripProc);
        _controller = Native.CreateWindowExW(0, ControllerClass, "CRG Monitor", Native.WS_POPUP, 0, 0, 0, 0, 0, 0, instance, 0);
        if (_controller == 0) throw new InvalidOperationException($"Cannot create the controller window, error {Marshal.GetLastSystemError()}.");
        Native.RegisterSuspendResumeNotification(_controller, 0);
        Native.RegisterShellHookWindow(_controller);
        _taskbarReader = new(taskbarClass, () => Native.PostMessageW(_controller, ButtonsMoved, 0, 0));
        Native.SetTimer(_controller, 1, PlacementIntervalMs, 0);
        Native.PostMessageW(_controller, Native.WM_TIMER, 1, 0); // The first one right away.
        _sampler = new(settings.RefreshSeconds * 1000, snapshot =>
        {
            _pending = snapshot;
            Native.PostMessageW(_controller, SampleReady, 0, 0);
        });
    }

    /// <summary>Shows the strip until the controller window is closed.</summary>
    /// <param name="taskbarClass">Tests use a window of their own instead of the real taskbar.</param>
    /// <param name="screens">And also screens of their own, by default the real ones.</param>
    /// <param name="activeWindow">And they say which window the user works with.</param>
    public static void Run(AppSettings settings, Updater updater, string taskbarClass = "Shell_TrayWnd", Func<IReadOnlyList<Screen>>? screens = null, Func<nint>? activeWindow = null)
    {
        var window = new StripWindow(settings, taskbarClass, updater, screens ?? Screens.All, activeWindow ?? Native.GetForegroundWindow);
        while (Native.GetMessageW(out var message, 0, 0, 0) > 0) Native.DispatchMessageW(message);
        window._sampler.Dispose();
        window._taskbarReader.Dispose();
        window._renderer.Dispose();
        foreach (string name in (string[])[ControllerClass, StripClass]) Native.UnregisterClassW(name, Native.GetModuleHandleW(0));
    }

    [UnmanagedCallersOnly]
    private static nint ControllerProc(nint hwnd, uint message, nint wParam, nint lParam)
    {
        try
        {
            if (s_current.OnControllerMessage(message, wParam)) return 0;
        }
        catch (Exception e) { ErrorLog.Write(e); }
        return Native.DefWindowProcW(hwnd, message, wParam, lParam);
    }

    [UnmanagedCallersOnly]
    private static nint StripProc(nint hwnd, uint message, nint wParam, nint lParam)
    {
        try
        {
            switch (message)
            {
                case Native.WM_MOUSEACTIVATE: return Native.MA_NOACTIVATE;
                case Native.WM_RBUTTONUP: s_current.ShowMenu(); return 0;
                case Native.WM_LBUTTONDOWN: s_current.StartDrag(PointOf(lParam)); return 0;
                case Native.WM_MOUSEMOVE: s_current.Drag(PointOf(lParam), held: (wParam & LeftButton) != 0); return 0;
                case Native.WM_LBUTTONUP: s_current.StopDrag(); return 0;
                case Native.WM_CAPTURECHANGED: s_current.EndDrag(); return 0;
                case Native.WM_DESTROY: s_current.OnStripDestroyed(hwnd); break;
            }
        }
        catch (Exception e) { ErrorLog.Write(e); }
        return Native.DefWindowProcW(hwnd, message, wParam, lParam);
    }

    private static Point PointOf(nint lParam) => new((short)lParam, (short)(lParam >> 16));

    private bool OnControllerMessage(uint message, nint wParam)
    {
        if (message == _taskbarCreated)
        {
            _taskbarReader.Forget();
            _showAt = Environment.TickCount64 + FirstButtonsMs;
            if (_owner != 0) DestroyStrip(); // A floating one has nothing to do with the taskbar.
            UpdatePlacement();
            return true;
        }
        if (message == _shellHook)
        {
            if (wParam is WindowCreated or WindowDestroyed) _taskbarReader.LookAgain();
            return true;
        }
        switch (message)
        {
            case Native.WM_TIMER:
                UpdatePlacement();
                HideOldValues();
                LookForUpdates();
                ReadAsAdministrator();
                return true;
            case ButtonsMoved:
                UpdatePlacement();
                return true;
            case Native.WM_MENUSELECT:
                // For an item that opens a submenu the number is only its position. A menu that closes has all the flags.
                Try((wParam >> 16 & Native.MF_POPUP) == 0 ? (ushort)wParam : 0);
                return true;
            case SampleReady:
                if (Interlocked.Exchange(ref _pending, null) is { } snapshot) Show(snapshot);
                return true;
            case Native.WM_POWERBROADCAST when wParam == Native.PBT_APMRESUMEAUTOMATIC:
                _sampler.RequestReset();
                return false;
            case Native.WM_SETTINGCHANGE or Native.WM_DISPLAYCHANGE:
                _lightTheme = ReadLightTheme();
                _taskbarReader.LookAgain();
                Redraw();
                return false;
            case Native.WM_DESTROY:
                Native.DeregisterShellHookWindow(_controller);
                DestroyStrip();
                Native.PostQuitMessage(0);
                return true;
        }
        return false;
    }

    private void Show(Snapshot snapshot)
    {
        (_snapshot, _shownAt) = (snapshot, Environment.TickCount64);
        if (_settings.OfferDisk(snapshot.Sensors)) SettingsStore.Save(_settings);
        foreach (var entry in _settings.Entries) HistoryOf(entry).Add(StripRenderer.GraphPercent(entry, snapshot));
        Redraw();
    }

    /// <summary>A driver that never answers stops the measuring. Then no value is better than an old one.</summary>
    private void HideOldValues()
    {
        if (_snapshot == Nothing || !IsTooOld(Environment.TickCount64 - _shownAt, _settings.RefreshSeconds)) return;
        _snapshot = Nothing;
        Redraw();
    }

    private void ReadAsAdministrator()
    {
        if (_temperatures.Tick(_settings.AdminTemperatures)) return;
        _settings.AdminTemperatures = false;
        SettingsStore.Save(_settings);
    }

    private void LookForUpdates()
    {
        if (_updater.Tick(Native.GetTickCount64(), _settings.CheckForUpdates)) Redraw();
    }

    internal static bool IsTooOld(long ageMs, int refreshSeconds) => ageMs > refreshSeconds * 1000 + 5000;

    private History HistoryOf(StripEntry entry)
    {
        if (!_histories.TryGetValue(entry.Id, out var history)) _histories[entry.Id] = history = new(HistoryLength);
        return history;
    }

    private void UpdatePlacement()
    {
        nint taskbar = Native.FindWindowW(_taskbarClass, null);
        nint tray = taskbar == 0 ? 0 : Native.FindWindowExW(taskbar, 0, "TrayNotifyWnd", null);
        Rect bar = default, area = default;
        bool found = tray != 0 && Native.GetWindowRect(taskbar, out bar) && Native.GetWindowRect(tray, out area);
        // A taskbar that hides itself only moves, so Windows still calls it visible.
        bool shown = found && bar.Width > 0 && bar.Height > 0 && Native.IsWindowVisible(taskbar);
        _presence.Update(shown, Environment.TickCount64);
        var placement = _settings.Placement;
        // Another program replaces the taskbar. The menu opens only from the strip, so without any nobody could even choose another place.
        if (placement.IsOnTaskbar() && _presence.IsGone)
        {
            placement = StripPlacement.Horizontal;
            _showAt = Environment.TickCount64 + FirstButtonsMs; // back on the taskbar
        }
        if (!placement.IsOnTaskbar())
        {
            _taskbarReader.IsWanted = shown && _settings.Placement.IsOnTaskbar(); // it is just coming back
            var screens = _screens();
            if (screens.Count == 0) return;
            var screen = Screens.Find(screens, _settings.Spot.Screen);
            bool covered = IsCovered(screen, taskbar);
            if (PrepareStrip(owner: 0)) PutStrip(new(placement, screen.Work, screen.Dpi, Spot: _settings.Spot), visible: !covered || _grip is not null);
            return;
        }
        if (!found)
        {
            _taskbarReader.IsWanted = false;
            DestroyStrip();
            return;
        }
        bool visible = shown && !IsFullscreenAppActive(taskbar);
        _taskbarReader.IsWanted = visible;
        if ((_strip == 0 || _owner == 0) && _taskbarReader.Latest?.AreOn(bar) != true && Environment.TickCount64 < _showAt) return;
        if (_place.Space != bar || _place.Tray != area) _taskbarReader.LookAgain();
        if (!PrepareStrip(taskbar)) return;
        PutStrip(new(placement, bar, Native.GetDpiForWindow(taskbar), area, _taskbarReader.Latest), visible);
        if (_visible) KeepInFrontOf(taskbar);
    }

    /// <summary>The free part of the taskbar for the strip. Without known buttons it is everything up to the clock.</summary>
    /// <param name="tray">The window with the icons next to the clock. In Windows 11 it can have an old size, then the buttons know better.</param>
    /// <param name="least">The smallest possible length of the strip.</param>
    internal static Stretch FreePart(StripPlacement placement, Rect taskbar, Rect tray, TaskbarButtons? buttons, int least)
    {
        bool side = StripRenderer.IsAtSide(taskbar.Height, taskbar.Width);
        int length = side ? taskbar.Height : taskbar.Width;
        var known = buttons?.AreOn(taskbar) == true ? buttons.All : [];
        int clock = known.Where(button => button.ByTheClock).Select(button => PartOf(button).Start).DefaultIfEmpty(Part(tray, taskbar).Start).Min();
        if (clock <= 0 || clock > length) clock = length;
        return TaskbarSpace.Find(placement, length, known.Select(PartOf), clock, least);

        Stretch PartOf(TaskbarButton button) => Part(button.Place, buttons!.Taskbar);
        Stretch Part(in Rect place, in Rect of) => side ? new(place.Top - of.Top, place.Bottom - of.Top) : new(place.Left - of.Left, place.Right - of.Left);
    }

    /// <summary>Creates the strip if there is none, or only one that belongs to something else.</summary>
    private bool PrepareStrip(nint owner)
    {
        if (_strip != 0 && _owner == owner && Native.IsWindow(_strip)) return true;
        DestroyStrip();
        CreateStrip(owner);
        return _strip != 0;
    }

    private void PutStrip(Place place, bool visible)
    {
        bool changed = place != _place || visible != _visible;
        _place = place;
        if (visible != _visible)
        {
            _visible = visible;
            if (!visible) Native.ShowWindow(_strip, Native.SW_HIDE);
        }
        if (changed) Redraw();
    }

    private void StartDrag(Point grip)
    {
        if (_place.Placement.IsOnTaskbar()) return;
        (_grip, _dragged) = (grip, false);
        Native.SetCapture(_strip);
    }

    /// <param name="point">Where the mouse is now, from the corner of the strip.</param>
    private void Drag(Point point, bool held)
    {
        if (_grip is not { } grip) return;
        if (!held) // The button was released where the strip could not see it.
        {
            StopDrag();
            return;
        }
        double start = DragStart * _place.Dpi / 96.0;
        if (!_dragged && Math.Abs(point.X - grip.X) < start && Math.Abs(point.Y - grip.Y) < start) return;
        var screens = _screens();
        if (screens.Count == 0 || !Native.GetWindowRect(_strip, out var strip)) return;
        _dragged = true;

        Point mouse = new(strip.Left + point.X, strip.Top + point.Y);
        var screen = Screens.Find(screens, _settings.Spot.Screen);
        foreach (var other in screens)
            if (other.Area.Contains(mouse)) screen = other;
        // On a screen with another scaling the strip gets larger or smaller, also the part that the mouse holds.
        double resize = (double)screen.Dpi / _place.Dpi, scale = screen.Dpi / 96.0;
        int Resized(int length) => (int)Math.Round(length * resize);
        if (resize != 1) _grip = grip = new(Resized(grip.X), Resized(grip.Y));
        _settings.Spot = new(screen.Name,
            ScreenEdge.At(mouse.X - grip.X, Resized(strip.Width), screen.Work.Left, screen.Work.Right, scale),
            ScreenEdge.At(mouse.Y - grip.Y, Resized(strip.Height), screen.Work.Top, screen.Work.Bottom, scale));
        UpdatePlacement();
    }

    private void StopDrag()
    {
        Native.ReleaseCapture();
        EndDrag(); // Windows calls it only when the strip still had the mouse.
    }

    /// <summary>After the button is released, or when Windows takes the mouse away, for example for a full-screen game.</summary>
    private void EndDrag()
    {
        bool moved = _grip is not null && _dragged;
        _grip = null;
        if (moved) SettingsStore.Save(_settings);
    }

    /// <summary>
    /// After a video on the whole screen Windows puts the taskbar back on top, also over the strip, which then cannot be seen.
    /// The strip goes right in front of the taskbar again, not over other windows that are always on top.
    /// </summary>
    private void KeepInFrontOf(nint taskbar)
    {
        nint justAbove = Native.GetWindow(taskbar, Native.GW_HWNDPREV);
        for (nint above = justAbove; above != 0; above = Native.GetWindow(above, Native.GW_HWNDPREV))
            if (above == _strip) return;
        Native.SetWindowPos(_strip, justAbove == 0 ? Native.HWND_TOPMOST : justAbove, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    /// <param name="owner">The taskbar, or zero for a floating strip.</param>
    private void CreateStrip(nint owner)
    {
        _strip = Native.CreateWindowExW(
            Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST,
            StripClass, "CRG Monitor", Native.WS_POPUP, 0, 0, 0, 0, owner, 0, Native.GetModuleHandleW(0), 0);
        if (_strip == 0) ErrorLog.Write(new InvalidOperationException($"Cannot create the strip window, error {Marshal.GetLastSystemError()}."));
        _owner = owner;
        _visible = false;
    }

    private void DestroyStrip()
    {
        EndDrag();
        if (_strip != 0 && Native.IsWindow(_strip)) Native.DestroyWindow(_strip);
        _strip = 0;
        _visible = false;
    }

    private void OnStripDestroyed(nint hwnd)
    {
        if (hwnd != _strip) return;
        _strip = 0;
        _visible = false;
    }

    /// <summary>Shows a look from the menu on the strip. Anything else brings back the chosen one.</summary>
    private void Try(int command)
    {
        if (!MenuCommand.IsAppearance(command)) command = 0;
        if (command == _tried) return;
        _tried = command;
        Redraw();
    }

    /// <summary>The settings with the look that the user tries now, and with the place where the strip really is.</summary>
    private AppSettings Shown()
    {
        if (_tried == 0 && _place.Placement == _settings.Placement) return _settings;
        var settings = AppSettings.Parse(_settings.Serialize());
        if (_tried != 0) MenuCommand.Apply(settings, _tried, [], (_, _) => null, out _);
        settings.Placement = _place.Placement;
        return settings;
    }

    private void Redraw()
    {
        if (_strip == 0 || !_visible) return;
        var settings = Shown();
        var (placement, space, dpi, tray, buttons, _) = _place;
        Size Draw(int free) => _renderer.Draw(settings, _snapshot, HistoryOf, space.Height, space.Width, dpi, _lightTheme, news: _updater.Available is not null, free);
        Size size;
        Point position;
        if (placement.IsOnTaskbar())
        {
            // The only place where the strip surely covers neither the Start button nor an app.
            if (buttons?.AreOn(space) != true) placement = StripPlacement.TaskbarEnd;
            var free = FreePart(placement, space, tray, buttons, _renderer.Least(settings, space.Height, space.Width, dpi));
            size = Draw(free.Length);
            position = StripRenderer.IsAtSide(space.Height, space.Width)
                ? new(space.Left, space.Top + free.Place(placement, size.Height, space.Height))
                : new(space.Left + free.Place(placement, size.Width, space.Width), space.Top);
        }
        else
        {
            size = Draw(int.MaxValue);
            position = CornerOf(size);
        }
        Native.UpdateLayeredWindow(_strip, 0, position, size, _renderer.Dc, default, 0, new BlendFunction(0, 0, 255, 1), Native.ULW_ALPHA);
        Native.ShowWindow(_strip, Native.SW_SHOWNOACTIVATE);
    }

    /// <summary>The place of a floating strip. It stays as far from the closer edges of the screen with any size.</summary>
    private Point CornerOf(Size size)
    {
        var (_, space, dpi, _, _, spot) = _place;
        return new(spot.Horizontal.Place(size.Width, space.Left, space.Right, dpi / 96.0), spot.Vertical.Place(size.Height, space.Top, space.Bottom, dpi / 96.0));
    }

    /// <summary>True when the active window covers the whole monitor with the taskbar and is not part of Windows itself.</summary>
    private bool IsFullscreenAppActive(nint taskbar)
    {
        nint active = _activeWindow(), monitor = Native.MonitorFromWindow(taskbar, 2);
        var info = new MonitorInfo { Size = sizeof(MonitorInfo) };
        return active != 0 && Native.MonitorFromWindow(active, 2) == monitor && Native.GetMonitorInfoW(monitor, ref info) && Covers(active, taskbar, info.Monitor, info.Work);
    }

    /// <summary>
    /// The same for a floating strip, but also while the user works on another screen and the app is still there.
    /// Windows puts only the taskbar behind such an app, the strip would stay over a film.
    /// </summary>
    private bool IsCovered(in Screen screen, nint taskbar)
    {
        nint active = _activeWindow();
        if (active != 0 && Covers(active, taskbar, screen.Area, screen.Work)) _covering = active;
        else if (_covering != 0 && (!IsShown(_covering) || !Covers(_covering, taskbar, screen.Area, screen.Work) || IsInFrontOf(_covering, active, screen.Area))) _covering = 0;
        return _covering != 0;
    }

    private static bool Covers(nint window, nint taskbar, in Rect monitor, in Rect workArea)
    {
        Native.GetWindowThreadProcessId(window, out uint process);
        Native.GetWindowThreadProcessId(taskbar, out uint explorer);
        if (process == explorer || !Native.GetWindowRect(window, out var rect)) return false;
        char* name = stackalloc char[64];
        int length = Native.GetClassNameW(window, name, 64);
        bool maximized = Native.IsZoomed(window) && (Native.GetWindowLongW(window, Native.GWL_STYLE) & Native.WS_CAPTION) == Native.WS_CAPTION;
        return HidesTaskbar(rect, maximized, monitor, workArea, new(name, length));
    }

    /// <summary>False also for a window on another virtual desktop, which Windows calls visible.</summary>
    private static bool IsShown(nint window)
    {
        int cloaked = 0;
        return Native.IsWindowVisible(window) && (Native.DwmGetWindowAttribute(window, Native.DWMWA_CLOAKED, &cloaked, sizeof(int)) != 0 || cloaked == 0);
    }

    /// <summary>True when the active window is on the screen and in front of the app. The desktop is always behind it.</summary>
    private static bool IsInFrontOf(nint app, nint active, in Rect screen)
    {
        if (active == 0 || !Native.GetWindowRect(active, out var rect) || !screen.Contains(new((rect.Left + rect.Right) / 2, (rect.Top + rect.Bottom) / 2))) return false;
        for (nint above = Native.GetWindow(app, Native.GW_HWNDPREV); above != 0; above = Native.GetWindow(above, Native.GW_HWNDPREV))
            if (above == active) return true;
        return false;
    }

    /// <param name="maximized">An ordinary maximized window with a title bar.</param>
    internal static bool HidesTaskbar(Rect window, bool maximized, Rect monitor, Rect workArea, ReadOnlySpan<char> windowClass) =>
        window.Left <= monitor.Left && window.Top <= monitor.Top && window.Right >= monitor.Right && window.Bottom >= monitor.Bottom
        // The Start menu and search are full-size system windows, the taskbar stays visible with them.
        && !windowClass.SequenceEqual("Windows.UI.Core.CoreWindow")
        // The desktop. A program that replaces the taskbar can have one of its own, in another process.
        && !windowClass.SequenceEqual("Progman") && !windowClass.SequenceEqual("WorkerW")
        // With an automatically hidden taskbar a maximized window covers everything, but the taskbar can still slide over it.
        && !(maximized && workArea == monitor);

    private static bool ReadLightTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is 1;
    }

    private void ShowMenu()
    {
        if (_asking)
        {
            // An open window can end up behind another program, for example after the report was pasted into the browser.
            Native.SetForegroundWindow(Native.GetLastActivePopup(_controller));
            return;
        }
        var sensors = _snapshot.Sensors;
        using var marks = new MenuMarks(_place.Dpi / 96.0);
        // Also a floating strip offers the places that the taskbar has now. One that nobody can see has no side.
        nint taskbar = Native.FindWindowW(_taskbarClass, null);
        bool side = Native.IsWindowVisible(taskbar) && Native.GetWindowRect(taskbar, out var bar) && StripRenderer.IsAtSide(bar.Height, bar.Width);
        nint menu = StripMenu.Create(_settings, sensors, marks, Autostart.Enabled, _updater.Available, canUpdate: !_updater.IsBusy, side, hasTaskbar: !_presence.IsGone);
        int command;
        bool dragged = false;
        try
        {
            Native.GetCursorPos(out var cursor);
            Native.SetForegroundWindow(_controller); // Without this the menu would not close on a click elsewhere.
            var drag = new MenuDrag(menu, _settings.Entries.Count, marks.GripReach, (from, to) =>
            {
                dragged = true;
                _settings.MoveTo(from, to);
                for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++) StripMenu.WriteEntry(menu, i, _settings, marks, side, replace: true);
                Redraw();
            });
            var choices = new MenuChoices(menu, choice =>
            {
                _tried = 0; // Also when something else is highlighted, for example after a tap. Drawing it now would flash the old look.
                Execute(choice, sensors);
                StripMenu.Refresh(menu, _settings, side);
            });
            using var filter = new MenuFilter(drag.Handle, choices.Handle);
            var limits = new MenuLimits { Size = sizeof(MenuLimits), Exclude = Reach() };
            // At the strip even when the mouse is already somewhere else.
            int x = Math.Clamp(cursor.X, limits.Exclude.Left, limits.Exclude.Right), y = Math.Clamp(cursor.Y, limits.Exclude.Top, limits.Exclude.Bottom);
            // Above or below the strip, because Windows opens the submenus to the right, and from the left side they would cover it.
            // Only a strip on a taskbar at the side of the screen has its menu beside it.
            bool beside = _place.Placement.IsOnTaskbar() && StripRenderer.IsAtSide(_place.Space.Height, _place.Space.Width);
            command = Native.TrackPopupMenuEx(menu, Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON | Native.TPM_BOTTOMALIGN | (beside ? 0 : Native.TPM_VERTICAL), x, y, _controller, (nint)(&limits));
        }
        finally
        {
            Native.DestroyMenu(menu);
            Try(0);
        }
        if (dragged) SettingsStore.Save(_settings);
        if (command != 0) Execute(command, sensors);
    }

    /// <summary>The place that the menu leaves free, so that the user sees the looks on the strip. It is enough for every look, a larger one could get under the menu.</summary>
    private Rect Reach()
    {
        var (placement, space, dpi, _, _, _) = _place;
        // On the taskbar only the length changes, and the menu is beside it.
        if (placement.IsOnTaskbar()) return Native.GetWindowRect(_strip, out var place) ? place : default;
        var size = _renderer.Largest(Shown(), space.Height, space.Width, dpi);
        var corner = CornerOf(size);
        return new(corner.X, corner.Y, corner.X + size.Width, corner.Y + size.Height);
    }


    /// <summary>Asks for a name. Null when the user cancels.</summary>
    private string? AskName(string sensor, string name)
    {
        var texts = MenuTexts.For(_settings.Language);
        var reading = _snapshot.Sensors.FirstOrDefault(reading => reading.Id == sensor);
        string title = reading.Id is null ? SensorId.Title(sensor, texts.Motherboard) : reading.Title(texts.Motherboard) + " = " + ValueText.Temperature(reading.Celsius);
        _asking = true;
        try { return NameDialog.Ask(_controller, texts, title, name); }
        finally { _asking = false; }
    }

    /// <summary>The report about the computer, with the temperatures the strip shows now.</summary>
    private void ShowReport()
    {
        var texts = MenuTexts.For(_settings.Language);
        var facts = PcFactsReader.Read(_snapshot);
        _asking = true;
        try { ReportDialog.Show(_controller, texts, PcReport.Build(facts), () => OpenPage(PcReport.IssueAddress(facts))); }
        finally { _asking = false; }
    }

    /// <summary>The browser opens the page, the app itself connects nowhere.</summary>
    private static void OpenPage(string address)
    {
        // What follows the question mark describes the computer, so it stays out of the log.
        if (!Native.OpenInBrowser(address)) ErrorLog.Write(new InvalidOperationException($"Windows cannot open {address.Split('?')[0]}."));
    }

    private void Execute(int command, SensorReading[] sensors)
    {
        switch (command)
        {
            case MenuCommand.Exit:
                Native.DestroyWindow(_controller);
                return;
            case MenuCommand.Autostart:
                Autostart.Enabled = !Autostart.Enabled;
                return;
            case MenuCommand.CheckNow:
                _updater.Check(Native.GetTickCount64());
                return;
            case MenuCommand.Update:
                _updater.Install(Native.GetTickCount64());
                return;
            case MenuCommand.Support:
                OpenPage(SupportPage.Url);
                return;
            case MenuCommand.Report:
                ShowReport();
                return;
        }
        if (!MenuCommand.Apply(_settings, command, sensors, AskName, out string? outdated)) return;
        if (outdated is not null) _histories.Remove(outdated);
        _sampler.IntervalMs = _settings.RefreshSeconds * 1000;
        SettingsStore.Save(_settings);
        UpdatePlacement(); // The strip could have left the taskbar, or come back to it.
        LookForUpdates();
        Redraw();
    }

    private static void RegisterClass(string name, nint instance, delegate* unmanaged<nint, uint, nint, nint, nint> procedure)
    {
        fixed (char* className = name)
        {
            var definition = new WndClass { WndProc = procedure, Instance = instance, ClassName = className, Cursor = Native.LoadCursorW(0, Native.IDC_ARROW) };
            if (Native.RegisterClassW(definition) == 0) throw new InvalidOperationException($"Cannot register window class {name}.");
        }
    }
}
