using System.Runtime.InteropServices;
using CrgMonitor;

/// <summary>Uses the menu and the name window like a person does.</summary>
public partial class OnScreenTests
{
    private const string MenuClass = "#32768", DialogClass = "#32770";
    private const uint KeyDown = 0x100, GetMenu = 0x1E1, Highlighted = 0x80;
    private const int Enter = 0x0D, Escape = 0x1B, Up = 0x26, LeftButton = 1, OkId = 1, CancelId = 2, EditId = 100, MessageTextId = 0xFFFF;
    private const uint Owner = 4;

    private static void OpenMenu(RunningStrip strip)
    {
        RunningStrip.WaitUntil(() => strip.IsVisible);
        Native.PostMessageW(strip.Window, Native.WM_RBUTTONUP, 0, 0);
        RunningStrip.WaitUntil(() => strip.Find(MenuClass) is not 0 and var menu && Native.IsWindowVisible(menu));
    }

    private static void Press(RunningStrip strip, int key) => Native.PostMessageW(strip.Controller, KeyDown, key, 0);

    /// <summary>
    /// Goes up until the item is highlighted, counted from the bottom, and then chooses it.
    /// Keys sent at once got lost now and then, and the mouse pointer under a new menu can move the highlight too.
    /// </summary>
    private static void Choose(RunningStrip strip, int fromBottom)
    {
        nint menu = RunningStrip.Send(strip.Find(MenuClass), GetMenu);
        int item = GetMenuItemCount(menu) - 1 - fromBottom;
        bool IsHighlighted() => (GetMenuState(menu, item, Native.MF_BYPOSITION) & Highlighted) != 0;
        RunningStrip.WaitUntil(() =>
        {
            if (!IsHighlighted()) Press(strip, Up);
            Thread.Sleep(100);
            return IsHighlighted();
        });
        Press(strip, Enter);
    }

    [ServerFact]
    public void The_menu_opens_on_a_right_click_and_its_last_item_ends_the_program()
    {
        using var taskbar = new FakeTaskbar();
        using var strip = new RunningStrip(new());
        OpenMenu(strip);
        Press(strip, Escape);
        RunningStrip.WaitUntil(() => strip.Find(MenuClass) == 0);
        OpenMenu(strip);
        Choose(strip, fromBottom: 0); // Exit
        RunningStrip.WaitUntil(() => !strip.IsRunning);
    }

    [ServerFact]
    public void The_menu_takes_the_strip_off_the_taskbar()
    {
        const int down = 0x28;
        using var taskbar = new FakeTaskbar();
        var settings = new AppSettings();
        using var strip = new RunningStrip(settings);
        OpenMenu(strip);
        nint menu = RunningStrip.Send(strip.Find(MenuClass), GetMenu);
        int rows = GetMenuItemCount(menu);
        int row = Enumerable.Range(0, rows).Single(i => GetSubMenu(menu, i) is not 0 and var choices && GetMenuItemID(choices, 0) == MenuCommand.Placement);
        nint placements = GetSubMenu(menu, row);
        Choose(strip, fromBottom: rows - 1 - row); // opens the choices
        bool IsHighlighted() => (GetMenuState(placements, (int)StripPlacement.Vertical, Native.MF_BYPOSITION) & Highlighted) != 0;
        RunningStrip.WaitUntil(() =>
        {
            if (!IsHighlighted()) Press(strip, down);
            Thread.Sleep(100);
            return IsHighlighted();
        });
        Press(strip, Enter);
        RunningStrip.WaitUntil(() => settings.Placement == StripPlacement.Vertical);
        RunningStrip.WaitUntil(() => strip.IsVisible && strip.Place.Bottom == FakeScreens.Main.Work.Bottom - ScreenEdge.Margin && strip.Place.Height > strip.Place.Width);
    }

    [ServerFact]
    public void The_details_of_the_pc_can_be_copied()
    {
        using var taskbar = new FakeTaskbar();
        using var strip = new RunningStrip(new());
        OpenMenu(strip);
        Choose(strip, fromBottom: 4); // About this PC, above the version, the check for updates, Support CRG Monitor and Exit
        RunningStrip.WaitUntil(() => strip.Find(DialogClass) is not 0 and var dialog && Native.IsWindowVisible(dialog));
        nint window = strip.Find(DialogClass);
        Native.PostMessageW(window, Native.WM_COMMAND, ReportDialog.CopyId, 0);
        RunningStrip.WaitUntil(() => ClipboardText() is { } text && text.StartsWith("CRG Monitor ", StringComparison.Ordinal) && text.Contains("\r\nCPU: "));
        Native.PostMessageW(window, Native.WM_COMMAND, ReportDialog.CloseId, 0);
        RunningStrip.WaitUntil(() => strip.Find(DialogClass) == 0);
    }

    [ServerFact]
    public unsafe void When_another_program_holds_the_clipboard_the_report_says_nothing_was_copied()
    {
        using var taskbar = new FakeTaskbar();
        using var strip = new RunningStrip(new());
        OpenMenu(strip);
        Choose(strip, fromBottom: 4);
        RunningStrip.WaitUntil(() => strip.Find(DialogClass) is not 0 and var dialog && Native.IsWindowVisible(dialog));
        nint report = strip.Find(DialogClass);

        // Whatever was in the clipboard before would be pasted instead of the report, without a word about it.
        RunningStrip.WaitUntil(() => Native.OpenClipboard(0));
        try
        {
            Native.EmptyClipboard();
            Native.PostMessageW(report, Native.WM_COMMAND, ReportDialog.CopyId, 0);
            RunningStrip.WaitUntil(() => OwnedDialog(report) != 0);
        }
        finally { Native.CloseClipboard(); }
        nint message = OwnedDialog(report);
        char* text = stackalloc char[256];
        Assert.Equal(MenuTexts.For(Language.English).CopyFailed, new string(text, 0, (int)Native.GetDlgItemTextW(message, MessageTextId, text, 256)));
        Native.PostMessageW(message, Native.WM_COMMAND, CancelId, 0); // the only button, OK, has the number of Cancel and ignores the one of OK
        RunningStrip.WaitUntil(() => OwnedDialog(report) == 0);

        Native.PostMessageW(report, Native.WM_COMMAND, ReportDialog.CopyId, 0); // the clipboard is free again
        RunningStrip.WaitUntil(() => ClipboardText() is { } copied && copied.StartsWith("CRG Monitor ", StringComparison.Ordinal));
        Native.PostMessageW(report, Native.WM_COMMAND, ReportDialog.CloseId, 0);
        RunningStrip.WaitUntil(() => strip.Find(DialogClass) == 0);
    }

    /// <summary>A visible window like a message box that belongs to another window.</summary>
    private static nint OwnedDialog(nint owner)
    {
        for (nint window = FindWindowExW(0, 0, DialogClass, null); window != 0; window = FindWindowExW(0, window, DialogClass, null))
            if (Native.GetWindow(window, Owner) == owner && Native.IsWindowVisible(window)) return window;
        return 0;
    }

    [ServerFact]
    public void A_click_on_the_strip_brings_back_the_report_from_behind_another_program()
    {
        using var taskbar = new FakeTaskbar();
        using var strip = new RunningStrip(new());
        OpenMenu(strip);
        Choose(strip, fromBottom: 4);
        RunningStrip.WaitUntil(() => strip.Find(DialogClass) is not 0 and var dialog && Native.IsWindowVisible(dialog));
        nint report = strip.Find(DialogClass);

        // The user pastes the text into the browser and the report stays open behind it.
        nint browser = taskbar.OpenOtherProgram();
        bool windowsLetsTestsInFront = IsInFrontWithin(browser, seconds: 3);
        Native.PostMessageW(strip.Window, Native.WM_RBUTTONUP, 0, 0);
        // On Windows Server 2022 the console of the build server keeps the front and the tests never get it, not even the report.
        // A person clicking the strip gives it the right to come forward, so only where Windows lets the tests in front can it be seen.
        if (windowsLetsTestsInFront) WaitUntilInFront(report, "The report");
        else Thread.Sleep(1000); // there is nothing to see that would tell when the click was handled
        Assert.Equal(0, strip.Find(MenuClass)); // no menu over the open report

        Native.PostMessageW(report, Native.WM_COMMAND, ReportDialog.CloseId, 0);
        RunningStrip.WaitUntil(() => strip.Find(DialogClass) == 0);
        OpenMenu(strip); // and the menu opens again
        Press(strip, Escape);
        RunningStrip.WaitUntil(() => strip.Find(MenuClass) == 0);
    }

    private static bool IsInFrontWithin(nint window, double seconds)
    {
        var time = System.Diagnostics.Stopwatch.StartNew();
        while (Native.GetForegroundWindow() != window)
        {
            if (time.Elapsed.TotalSeconds > seconds) return false;
            Thread.Sleep(10);
        }
        return true;
    }

    private static void WaitUntilInFront(nint window, string what)
    {
        try { RunningStrip.WaitUntil(() => Native.GetForegroundWindow() == window); }
        catch (Exception e) when (e is not OutOfMemoryException) { Assert.Fail($"{what} 0x{window:X} did not get in front, now {Front()}."); }
    }

    /// <summary>Which window is in front, for the message of a failed test.</summary>
    private static unsafe string Front()
    {
        nint window = Native.GetForegroundWindow();
        char* name = stackalloc char[64];
        int length = window == 0 ? 0 : Native.GetClassNameW(window, name, 64);
        Native.GetWindowThreadProcessId(window, out uint process);
        return $"0x{window:X} {new string(name, 0, length)} of process {process} is in front, the tests are {Environment.ProcessId}";
    }

    private static unsafe string? ClipboardText()
    {
        if (!Native.OpenClipboard(0)) return null;
        try
        {
            nint memory = GetClipboardData(Native.CF_UNICODETEXT);
            char* text = memory == 0 ? null : (char*)Native.GlobalLock(memory);
            if (text == null) return null;
            try { return new string(text); }
            finally { Native.GlobalUnlock(memory); }
        }
        finally { Native.CloseClipboard(); }
    }

    [ServerFact]
    public void One_click_in_the_menu_starts_the_update()
    {
        var started = new List<string>();
        using var taskbar = new FakeTaskbar();
        using var strip = new RunningStrip(new(), new(argument => { started.Add(argument); return 0; }, () => new(1, 1, 0), Native.GetTickCount64()));
        OpenMenu(strip);
        Choose(strip, fromBottom: 2); // Update to 1.1.0, above Support CRG Monitor and Exit
        RunningStrip.WaitUntil(() => started.Count > 0);
        Assert.Equal(["--update"], started);
    }

    [ServerFact]
    public void An_item_can_be_dragged_by_its_dots_and_the_order_is_saved()
    {
        Directory.CreateDirectory(TestSetup.Folder);
        File.Delete(TestSetup.Settings);
        var settings = new AppSettings();
        using var taskbar = new FakeTaskbar();
        using var strip = new RunningStrip(settings);
        OpenMenu(strip);
        nint window = strip.Find(MenuClass), menu = RunningStrip.Send(window, GetMenu);
        nint At(int row)
        {
            Assert.True(Native.GetMenuItemRect(0, menu, row, out var place));
            return (nint)(uint)((place.Top + place.Bottom) / 2 << 16 | place.Left + 10 & 0xFFFF);
        }
        Native.PostMessageW(window, Native.WM_LBUTTONDOWN, LeftButton, At(0));
        Native.PostMessageW(window, Native.WM_MOUSEMOVE, LeftButton, At(1));
        Native.PostMessageW(window, Native.WM_MOUSEMOVE, LeftButton, At(2));
        Native.PostMessageW(window, Native.WM_LBUTTONUP, 0, At(2));
        RunningStrip.WaitUntil(() => settings.Entries[2].Id == "cpu");
        Assert.NotEqual(0, strip.Find(MenuClass)); // the menu stays open
        Press(strip, Escape);
        RunningStrip.WaitUntil(() => File.Exists(TestSetup.Settings));
        Assert.Equal(["gpu", "ram", "cpu"], SettingsStore.Load().Entries.Select(entry => entry.Id));
    }

    [ServerFact]
    public void The_name_window_returns_the_entered_name_or_nothing()
    {
        Assert.Equal("Voda", Ask(dialog =>
        {
            Assert.Equal("Old name", TextOf(dialog));
            Native.SetDlgItemTextW(dialog, EditId, "Voda");
            Native.PostMessageW(dialog, Native.WM_COMMAND, OkId, 0);
        }));
        Assert.Null(Ask(dialog => Native.PostMessageW(dialog, Native.WM_COMMAND, CancelId, 0)));
    }

    private static string? Ask(Action<nint> answer)
    {
        string? result = "nothing yet";
        uint threadId = 0;
        using var started = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            threadId = Native.GetCurrentThreadId();
            started.Set();
            result = NameDialog.Ask(0, MenuTexts.For(Language.Slovak), "R&D sensor = 40 °C", "Old name");
        });
        thread.Start();
        started.Wait();
        RunningStrip.WaitUntil(() => RunningStrip.Find(threadId, DialogClass) is not 0 and var dialog && Native.IsWindowVisible(dialog));
        answer(RunningStrip.Find(threadId, DialogClass));
        Assert.True(thread.Join(5000));
        return result;
    }

    private static unsafe string TextOf(nint dialog)
    {
        char* text = stackalloc char[64];
        return new(text, 0, (int)Native.GetDlgItemTextW(dialog, EditId, text, 64));
    }

    [LibraryImport("user32")]
    private static partial int GetMenuItemCount(nint menu);
    [LibraryImport("user32")]
    private static partial nint GetSubMenu(nint menu, int position);
    [LibraryImport("user32")]
    private static partial int GetMenuItemID(nint menu, int position);
    [LibraryImport("user32")]
    private static partial uint GetMenuState(nint menu, int item, uint flags);
    [LibraryImport("user32")]
    private static partial nint GetClipboardData(uint format);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint after, string className, string? title);
}
