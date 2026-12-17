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

    private const int CommandTemperatures = 1, CommandAutostart = 2, CommandExit = 3, CommandRefresh = 10, CommandStyle = 20,
        CommandTheme = 30, CommandGraph = 40, CommandLanguage = 60, CommandAdd = 500, CommandEntry = 1000, CommandsPerEntry = 50;
    // Commands of one item, counted from its first one.
    private const int EntryShow = 0, EntryMode = 1, EntryLeft = 4, EntryRight = 5, EntryRename = 6, EntryRemove = 7, EntryLimit = 10;

    private static StripWindow s_current = null!;

    private readonly AppSettings _settings;
    private readonly StripRenderer _renderer = new();
    private readonly Dictionary<string, History> _histories = [];
    private readonly uint _taskbarCreated = Native.RegisterWindowMessageW("TaskbarCreated");
    private readonly nint _controller;
    private readonly Sampler _sampler;

    private Snapshot _snapshot = new(null, null, null, []);
    private volatile Snapshot? _pending;
    private nint _strip, _owner;
    private (int Right, int Top, int Height, int TaskbarWidth, uint Dpi) _place;
    private bool _visible, _lightTheme, _asking;

    private StripWindow(AppSettings settings)
    {
        s_current = this;
        _settings = settings;
        _lightTheme = ReadLightTheme();
        nint instance = Native.GetModuleHandleW(0);
        RegisterClass(ControllerClass, instance, &ControllerProc);
        RegisterClass(StripClass, instance, &StripProc);
        _controller = Native.CreateWindowExW(0, ControllerClass, "CRG Monitor", Native.WS_POPUP, 0, 0, 0, 0, 0, 0, instance, 0);
        if (_controller == 0) throw new InvalidOperationException($"Cannot create the controller window, error {Marshal.GetLastSystemError()}.");
        Native.RegisterSuspendResumeNotification(_controller, 0);
        Native.SetTimer(_controller, 1, PlacementIntervalMs, 0);
        UpdatePlacement();
        _sampler = new(settings.RefreshSeconds * 1000, snapshot =>
        {
            _pending = snapshot;
            Native.PostMessageW(_controller, SampleReady, 0, 0);
        });
    }

    public static void Run(AppSettings settings)
    {
        var window = new StripWindow(settings);
        while (Native.GetMessageW(out var message, 0, 0, 0) > 0) Native.DispatchMessageW(message);
        window._sampler.Dispose();
        window._renderer.Dispose();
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
        _snapshot = snapshot;
        foreach (var entry in _settings.Entries) HistoryOf(entry).Add(StripRenderer.GraphPercent(entry, snapshot));
        Redraw();
    }

    private History HistoryOf(StripEntry entry)
    {
        if (!_histories.TryGetValue(entry.Id, out var history)) _histories[entry.Id] = history = new(HistoryLength);
        return history;
    }

    private void UpdatePlacement()
    {
        nint taskbar = Native.FindWindowW("Shell_TrayWnd", null);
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
        var size = _renderer.Draw(_settings, _snapshot, HistoryOf, _place.Height, _place.TaskbarWidth, _place.Dpi, _lightTheme);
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
        bool covers = rect.Left <= info.Monitor.Left && rect.Top <= info.Monitor.Top && rect.Right >= info.Monitor.Right && rect.Bottom >= info.Monitor.Bottom;
        if (!covers) return false;

        // The Start menu and search are full-size system windows, the taskbar stays visible with them.
        char* name = stackalloc char[64];
        int length = Native.GetClassNameW(active, name, 64);
        return !new ReadOnlySpan<char>(name, length).SequenceEqual("Windows.UI.Core.CoreWindow");
    }

    private static bool ReadLightTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is 1;
    }

    private void ShowMenu()
    {
        if (_asking) return;
        var sensors = _snapshot.Sensors;
        var texts = MenuTexts.For(_settings.Language);
        using var marks = new MenuMarks(_place.Dpi / 96.0);
        nint menu = Native.CreatePopupMenu();
        int command;
        bool dragged = false;
        try
        {
            for (int i = 0; i < _settings.Entries.Count; i++) AddEntry(menu, i, texts, marks);
            AddItem(menu, CommandTemperatures, texts.Temperatures, _settings.ShowTemperatures);
            AddSensors(menu, sensors, texts);
            AddSeparator(menu);
            AddChoices<StripStyle>(menu, texts.Look, CommandStyle, texts.Name, _settings.Style);
            // Two looks have no graph, or only a thin bar.
            AddChoices<GraphStyle>(menu, texts.GraphType, CommandGraph, texts.Name, _settings.Graph, enabled: _settings.Style is not (StripStyle.Big or StripStyle.Columns));
            AddChoices<ColorTheme>(menu, texts.Colors, CommandTheme, texts.Name, _settings.Theme);
            nint refresh = Native.CreatePopupMenu();
            foreach (int seconds in AppSettings.RefreshChoices)
                AddItem(refresh, CommandRefresh + seconds, $"{seconds} s", _settings.RefreshSeconds == seconds, radio: true);
            Native.AppendMenuW(menu, Native.MF_POPUP, refresh, texts.Refresh);
            AddChoices<Language>(menu, texts.LanguageMenu, CommandLanguage, MenuTexts.OwnName, _settings.Language);
            AddItem(menu, CommandAutostart, texts.Autostart, Autostart.Enabled);
            AddSeparator(menu);
            AddItem(menu, CommandExit, texts.Exit, false);
            foreach (int item in (int[])[CommandTemperatures, CommandAutostart]) Native.SetMenuItemBitmaps(menu, item, 0, 0, marks.Check);

            Native.GetCursorPos(out var cursor);
            Native.SetForegroundWindow(_controller); // Without this the menu would not close on a click elsewhere.
            using var drag = new MenuDrag(menu, _settings.Entries.Count, marks.GripReach, (from, to) =>
            {
                dragged = true;
                _settings.MoveTo(from, to);
                for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++) AddEntry(menu, i, texts, marks, replace: true);
                Redraw();
            });
            command = Native.TrackPopupMenuEx(menu,
                Native.TPM_RETURNCMD | Native.TPM_NONOTIFY | Native.TPM_RIGHTBUTTON | Native.TPM_BOTTOMALIGN, cursor.X, cursor.Y, _controller, 0);
        }
        finally { Native.DestroyMenu(menu); }
        if (dragged) SettingsStore.Save(_settings);
        if (command != 0) Execute(command, sensors);
    }

    /// <summary>Writes the row of one item with its submenu. The rows have the same order as the items on the strip.</summary>
    /// <param name="replace">The row exists already. Windows then destroys its old submenu.</param>
    private void AddEntry(nint menu, int index, MenuTexts texts, MenuMarks marks, bool replace = false)
    {
        var entry = _settings.Entries[index];
        int command = CommandEntry + index * CommandsPerEntry;
        bool hasGraph = _settings.Style != StripStyle.Columns;
        nint submenu = Native.CreatePopupMenu();
        AddItem(submenu, command + EntryShow, texts.Show, entry.Visible);
        AddSeparator(submenu);
        AddItem(submenu, command + EntryMode + (int)DisplayMode.Number, texts.Number, entry.Mode == DisplayMode.Number, radio: true, enabled: hasGraph);
        AddItem(submenu, command + EntryMode + (int)DisplayMode.Graph, texts.Graph, entry.Mode == DisplayMode.Graph, radio: true, enabled: hasGraph);
        AddItem(submenu, command + EntryMode + (int)DisplayMode.Both, texts.NumberAndGraph, entry.Mode == DisplayMode.Both, radio: true, enabled: hasGraph);
        AddSeparator(submenu);
        AddItem(submenu, command + EntryLeft, texts.MoveLeft, false, enabled: _settings.CanMove(entry.Id, -1));
        AddItem(submenu, command + EntryRight, texts.MoveRight, false, enabled: _settings.CanMove(entry.Id, 1));
        if (entry.Metric is null)
        {
            AddSeparator(submenu);
            AddItem(submenu, command + EntryRename, texts.Rename, false);
            nint limits = Native.CreatePopupMenu();
            foreach (var (choice, limit) in StripEntry.LimitChoices.Index())
                AddItem(limits, command + EntryLimit + choice, $"{limit} °C", entry.Limit == limit, radio: true);
            Native.AppendMenuW(submenu, Native.MF_POPUP, limits, texts.RedFrom);
            AddItem(submenu, command + EntryRemove, texts.Remove, false);
        }
        uint flags = Native.MF_POPUP | (entry.Visible ? Native.MF_CHECKED : 0);
        if (replace) Native.ModifyMenuW(menu, index, Native.MF_BYPOSITION | flags, submenu, MenuText(entry.Title));
        else Native.AppendMenuW(menu, flags, submenu, MenuText(entry.Title));
        Native.SetMenuItemBitmaps(menu, index, Native.MF_BYPOSITION, marks.Grip, marks.CheckedGrip);
    }

    /// <summary>Offers every sensor with its current value. The ones that are already on the strip are only marked.</summary>
    private void AddSensors(nint menu, SensorReading[] sensors, MenuTexts texts)
    {
        nint submenu = Native.CreatePopupMenu();
        foreach (var (index, sensor) in sensors.Index())
        {
            bool used = _settings.Find(sensor.Id) is not null;
            AddItem(submenu, CommandAdd + index, MenuText(sensor.Title(texts.Motherboard)) + "\t" + ValueText.Temperature(sensor.Celsius), used, enabled: !used);
        }
        Native.AppendMenuW(menu, Native.MF_POPUP | (sensors.Length > 0 && _settings.CanAdd ? 0 : Native.MF_GRAYED), submenu, texts.AddTemperature);
    }

    /// <summary>In a menu a single ampersand would underline the next letter.</summary>
    private static string MenuText(string text) => text.Replace("&", "&&");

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

    /// <summary>A submenu in which exactly one item is chosen. Item commands follow the order of the enum.</summary>
    private static void AddChoices<T>(nint menu, string title, int firstCommand, Func<T, string> name, T current, bool enabled = true) where T : struct, Enum
    {
        nint submenu = Native.CreatePopupMenu();
        foreach (var (index, choice) in Enum.GetValues<T>().Index())
            AddItem(submenu, firstCommand + index, name(choice), EqualityComparer<T>.Default.Equals(choice, current), radio: true);
        Native.AppendMenuW(menu, Native.MF_POPUP | (enabled ? 0 : Native.MF_GRAYED), submenu, title);
    }

    private static void AddItem(nint menu, int command, string text, bool isChecked, bool radio = false, bool enabled = true) =>
        Native.AppendMenuW(menu, Native.MF_STRING | (isChecked ? Native.MF_CHECKED : 0) | (radio ? Native.MFT_RADIOCHECK : 0) | (enabled ? 0 : Native.MF_GRAYED), command, text);

    private static void AddSeparator(nint menu) => Native.AppendMenuW(menu, Native.MF_SEPARATOR, 0, null);

    private void Execute(int command, SensorReading[] sensors)
    {
        switch (command)
        {
            case CommandExit:
                Native.DestroyWindow(_controller);
                return;
            case CommandAutostart:
                Autostart.Enabled = !Autostart.Enabled;
                return;
            case CommandTemperatures:
                _settings.ShowTemperatures = !_settings.ShowTemperatures;
                break;
            case >= CommandEntry:
                var (index, action) = Math.DivRem(command - CommandEntry, CommandsPerEntry);
                ExecuteEntry(_settings.Entries[index], action);
                break;
            case >= CommandAdd:
                string sensor = sensors[command - CommandAdd].Id;
                if (AskName(sensor, SensorId.DefaultName(sensor)) is not { } name) return;
                _settings.Add(sensor, name);
                break;
            case >= CommandLanguage:
                _settings.Language = (Language)(command - CommandLanguage);
                break;
            case >= CommandGraph:
                _settings.Graph = (GraphStyle)(command - CommandGraph);
                break;
            case >= CommandTheme:
                _settings.Theme = (ColorTheme)(command - CommandTheme);
                break;
            case >= CommandStyle:
                _settings.Style = (StripStyle)(command - CommandStyle);
                break;
            default:
                _settings.RefreshSeconds = command - CommandRefresh;
                _sampler.IntervalMs = _settings.RefreshSeconds * 1000;
                break;
        }
        SettingsStore.Save(_settings);
        Redraw();
    }

    private void ExecuteEntry(StripEntry entry, int action)
    {
        switch (action)
        {
            case EntryShow:
                _settings.Update(entry with { Visible = !entry.Visible });
                break;
            case EntryLeft or EntryRight:
                _settings.Move(entry.Id, action == EntryLeft ? -1 : 1);
                break;
            case EntryRename:
                if (AskName(entry.Id, entry.Name) is { } name) _settings.Update(entry with { Name = name });
                break;
            case EntryRemove:
                _settings.Remove(entry.Id);
                _histories.Remove(entry.Id);
                break;
            case >= EntryLimit:
                _settings.Update(entry with { Limit = StripEntry.LimitChoices[action - EntryLimit] });
                _histories.Remove(entry.Id); // The old values were drawn for another limit.
                break;
            default:
                _settings.Update(entry with { Mode = (DisplayMode)(action - EntryMode) });
                break;
        }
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
