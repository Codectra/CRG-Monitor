using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CrgMonitor.Core;
using Microsoft.Win32;

namespace CrgMonitor;

/// <summary>
/// The strip next to the taskbar arrow. A hidden controller window receives timers and system messages.
/// The visible strip belongs to the taskbar, so it stays above it, and is recreated whenever Explorer restarts.
/// </summary>
internal sealed unsafe class StripWindow
{
    public const string ControllerClass = "CrgMonitorController";
    private const string StripClass = "CrgMonitorStrip";
    private const uint SampleReady = Native.WM_APP + 1;
    private const int PlacementIntervalMs = 500, HistoryLength = 240;

    private static StripWindow s_current = null!;

    private readonly AppSettings _settings;
    private readonly string _taskbarClass;
    private readonly StripRenderer _renderer = new();
    private readonly Dictionary<string, History> _histories = [];
    private readonly PortableTemperatures _temperatures = new();
    private readonly uint _taskbarCreated = Native.RegisterWindowMessageW("TaskbarCreated");
    private readonly nint _controller;
    private readonly Sampler _sampler;
    private readonly Updater _updater;

    private static readonly Snapshot Nothing = new(null, null, null, []);

    private Snapshot _snapshot = Nothing;
    private long _shownAt;
    private volatile Snapshot? _pending;
    private nint _strip, _owner;
    private (int Right, int Top, int Height, int TaskbarWidth, uint Dpi) _place;
    private bool _visible, _lightTheme, _asking;

    private StripWindow(AppSettings settings, string taskbarClass, Updater updater)
    {
        s_current = this;
        (_settings, _taskbarClass, _updater) = (settings, taskbarClass, updater);
        _lightTheme = ReadLightTheme();
        nint instance = Native.GetModuleHandleW(0);
        RegisterClass(ControllerClass, instance, &ControllerProc);
        RegisterClass(StripClass, instance, &StripProc);
        _controller = Native.CreateWindowExW(0, ControllerClass, "CRG Monitor", Native.WS_POPUP, 0, 0, 0, 0, 0, 0, instance, 0);
        if (_controller == 0) throw new InvalidOperationException($"Cannot create the controller window, error {Marshal.GetLastSystemError()}.");
        Native.RegisterSuspendResumeNotification(_controller, 0);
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
    public static void Run(AppSettings settings, Updater updater, string taskbarClass = "Shell_TrayWnd")
    {
        var window = new StripWindow(settings, taskbarClass, updater);
        while (Native.GetMessageW(out var message, 0, 0, 0) > 0) Native.DispatchMessageW(message);
        window._sampler.Dispose();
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
                case Native.WM_DESTROY: s_current.OnStripDestroyed(hwnd); break;
            }
        }
        catch (Exception e) { ErrorLog.Write(e); }
        return Native.DefWindowProcW(hwnd, message, wParam, lParam);
    }

    private bool OnControllerMessage(uint message, nint wParam)
    {
        if (message == _taskbarCreated)
        {
            DestroyStrip();
            UpdatePlacement();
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
            case SampleReady:
                if (Interlocked.Exchange(ref _pending, null) is { } snapshot) Show(snapshot);
                return true;
            case Native.WM_POWERBROADCAST when wParam == Native.PBT_APMRESUMEAUTOMATIC:
                _sampler.RequestReset();
                return false;
            case Native.WM_SETTINGCHANGE or Native.WM_DISPLAYCHANGE:
                _lightTheme = ReadLightTheme();
                Redraw();
                return false;
            case Native.WM_DESTROY:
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
        if (tray == 0 || !Native.GetWindowRect(taskbar, out var bar) || !Native.GetWindowRect(tray, out var area))
        {
            DestroyStrip();
            return;
        }
        if (_strip == 0 || _owner != taskbar || !Native.IsWindow(_strip))
        {
            DestroyStrip();
            CreateStrip(taskbar);
            if (_strip == 0) return;
        }

        bool visible = bar.Width > bar.Height && Native.IsWindowVisible(taskbar) && !IsFullscreenAppActive(taskbar);
        var place = (area.Left, bar.Top, bar.Height, bar.Width, Native.GetDpiForWindow(taskbar));
        bool changed = place != _place || visible != _visible;
        _place = place;
        if (visible != _visible)
        {
            _visible = visible;
            if (!visible) Native.ShowWindow(_strip, Native.SW_HIDE);
        }
        if (changed) Redraw();
        if (_visible) KeepInFrontOf(taskbar);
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

    private void CreateStrip(nint taskbar)
    {
        _strip = Native.CreateWindowExW(
            Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST,
            StripClass, "CRG Monitor", Native.WS_POPUP, 0, 0, 0, 0, taskbar, 0, Native.GetModuleHandleW(0), 0);
        if (_strip == 0) ErrorLog.Write(new InvalidOperationException($"Cannot create the strip window, error {Marshal.GetLastSystemError()}."));
        _owner = taskbar;
        _visible = false;
    }

    private void DestroyStrip()
    {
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

    private void Redraw()
    {
        if (_strip == 0 || !_visible) return;
        var size = _renderer.Draw(_settings, _snapshot, HistoryOf, _place.Height, _place.TaskbarWidth, _place.Dpi, _lightTheme, news: _updater.Available is not null);
        var position = new Point(_place.Right - size.Width, _place.Top);
        Native.UpdateLayeredWindow(_strip, 0, position, size, _renderer.Dc, default, 0, new BlendFunction(0, 0, 255, 1), Native.ULW_ALPHA);
        Native.ShowWindow(_strip, Native.SW_SHOWNOACTIVATE);
    }

    /// <summary>True when the active window covers the whole monitor with the taskbar and is not part of Windows itself.</summary>
    private static bool IsFullscreenAppActive(nint taskbar)
    {
        nint active = Native.GetForegroundWindow();
        if (active == 0) return false;
        Native.GetWindowThreadProcessId(active, out uint activeProcess);
        Native.GetWindowThreadProcessId(taskbar, out uint explorer);
        if (activeProcess == explorer) return false;

        nint monitor = Native.MonitorFromWindow(taskbar, 2);
        var info = new MonitorInfo { Size = sizeof(MonitorInfo) };
        if (Native.MonitorFromWindow(active, 2) != monitor || !Native.GetMonitorInfoW(monitor, ref info) || !Native.GetWindowRect(active, out var rect)) return false;
        char* name = stackalloc char[64];
        int length = Native.GetClassNameW(active, name, 64);
        bool maximized = Native.IsZoomed(active) && (Native.GetWindowLongW(active, Native.GWL_STYLE) & Native.WS_CAPTION) == Native.WS_CAPTION;
        return HidesTaskbar(rect, maximized, info.Monitor, info.Work, new(name, length));
    }

    /// <param name="maximized">An ordinary maximized window with a title bar.</param>
    internal static bool HidesTaskbar(Rect window, bool maximized, Rect monitor, Rect workArea, ReadOnlySpan<char> windowClass) =>
        window.Left <= monitor.Left && window.Top <= monitor.Top && window.Right >= monitor.Right && window.Bottom >= monitor.Bottom
        // The Start menu and search are full-size system windows, the taskbar stays visible with them.
        && !windowClass.SequenceEqual("Windows.UI.Core.CoreWindow")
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
        nint menu = StripMenu.Create(_settings, sensors, marks, Autostart.Enabled, _updater.Available, canUpdate: !_updater.IsBusy);
        int command;
        bool dragged = false;
        try
        {
            Native.GetCursorPos(out var cursor);
            Native.SetForegroundWindow(_controller); // Without this the menu would not close on a click elsewhere.
            using var drag = new MenuDrag(menu, _settings.Entries.Count, marks.GripReach, (from, to) =>
            {
                dragged = true;
                _settings.MoveTo(from, to);
                for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++) StripMenu.WriteEntry(menu, i, _settings, marks, replace: true);
                Redraw();
            });
            command = Native.TrackPopupMenuEx(menu,
                Native.TPM_RETURNCMD | Native.TPM_NONOTIFY | Native.TPM_RIGHTBUTTON | Native.TPM_BOTTOMALIGN, cursor.X, cursor.Y, _controller, 0);
        }
        finally { Native.DestroyMenu(menu); }
        if (dragged) SettingsStore.Save(_settings);
        if (command != 0) Execute(command, sensors);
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
        _asking = true;
        try { ReportDialog.Show(_controller, texts, PcReport.Build(PcFactsReader.Read(_snapshot))); }
        finally { _asking = false; }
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
            case MenuCommand.Update:
                _updater.Install(Native.GetTickCount64());
                return;
            case MenuCommand.Support:
                SupportPage.Open();
                return;
            case MenuCommand.Report:
                ShowReport();
                return;
        }
        if (!MenuCommand.Apply(_settings, command, sensors, AskName, out string? outdated)) return;
        if (outdated is not null) _histories.Remove(outdated);
        _sampler.IntervalMs = _settings.RefreshSeconds * 1000;
        SettingsStore.Save(_settings);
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
