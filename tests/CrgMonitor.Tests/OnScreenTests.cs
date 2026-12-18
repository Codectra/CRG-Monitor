using System.Runtime.InteropServices;
using CrgMonitor;

/// <summary>Uses the menu and the name window like a person does.</summary>
public partial class OnScreenTests
{
    private const string MenuClass = "#32768", DialogClass = "#32770";
    private const uint KeyDown = 0x100, GetMenu = 0x1E1, Highlighted = 0x80;
    private const int Enter = 0x0D, Escape = 0x1B, Up = 0x26, LeftButton = 1, OkId = 1, CancelId = 2, EditId = 100;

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

    // Experiment only: why the update test fails on Windows Server 2022.
    [ServerFact]
    public void Experiment_menu_on_windows_10()
    {
        var lines = new List<string>();
        // Exactly like the real test, without any waiting. The last one is the behaviour before #14.
        foreach (var (keep, topmost) in new[] { (true, true), (false, true), (true, false), (false, false) })
        {
            StripWindow.DisableKeep = !keep;
            FakeTaskbar.Topmost = topmost;
            int ok = 0, raisesInRun = 0;
            var notes = new List<string>();
            for (int i = 0; i < 15; i++)
            {
                var started = new List<string>();
                using var taskbar = new FakeTaskbar();
                using var strip = new RunningStrip(new(), new(argument => { started.Add(argument); return 0; }, () => new(1, 1, 0), Native.GetTickCount64()));
                int raises = StripWindow.Raises;
                StripWindow.LastCommand = -2;
                OpenMenu(strip);
                bool behindOpen = !taskbar.IsBehind(strip.Window);
                Press(strip, Up);
                Press(strip, Up);
                Press(strip, Up);
                Press(strip, Enter);
                string foreground = ClassOf(Native.GetForegroundWindow());
                var time = System.Diagnostics.Stopwatch.StartNew();
                while (started.Count == 0 && time.Elapsed.TotalSeconds < 4) Thread.Sleep(10);
                raisesInRun += StripWindow.Raises - raises;
                if (started.Count > 0) ok++;
                else notes.Add($"#{i} behind at open {behindOpen}, foreground {foreground}, raises {StripWindow.Raises - raises}, command {StripWindow.LastCommand}, menu open now {strip.Find(MenuClass) != 0}");
                if (strip.Find(MenuClass) != 0) { Press(strip, Escape); Thread.Sleep(200); }
            }
            lines.Add($"keep in front {keep}, topmost taskbar {topmost}: {ok}/15 started, raises {raisesInRun}. {string.Join(" | ", notes)}");
        }
        Assert.Fail(string.Join("\n", lines));
    }

    private static unsafe string ClassOf(nint window)
    {
        char* name = stackalloc char[64];
        return window == 0 ? "none" : new(name, 0, Native.GetClassNameW(window, name, 64));
    }

    private static unsafe string TextOf(nint dialog)
    {
        char* text = stackalloc char[64];
        return new(text, 0, (int)Native.GetDlgItemTextW(dialog, EditId, text, 64));
    }

    [LibraryImport("user32")]
    private static partial int GetMenuItemCount(nint menu);
    [LibraryImport("user32")]
    private static partial uint GetMenuState(nint menu, int item, uint flags);
}
