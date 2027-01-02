using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using CrgMonitor;

/// <summary>Uses the menu and the name window like a person does.</summary>
public partial class OnScreenTests
{
    private const uint GetFont = 0x31;
    private const int ButtonEdge = 5;
    private const string MenuClass = "#32768", DialogClass = "#32770";
    private const uint KeyDown = 0x100, GetMenu = 0x1E1, Highlighted = 0x80;
    private const int Enter = 0x0D, Escape = 0x1B, Up = 0x26, Down = 0x28, LeftButton = 1, OkId = 1, CancelId = 2, EditId = 100, MessageTextId = 0xFFFF;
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
        int item = Native.GetMenuItemCount(menu) - 1 - fromBottom;
        bool IsHighlighted() => Is(Highlighted, menu, item);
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

    /// <summary>Opens the submenu that starts with the given command.</summary>
    private static nint OpenChoices(RunningStrip strip, int first)
    {
        nint menu = MainMenu(strip);
        int rows = Native.GetMenuItemCount(menu);
        int row = Enumerable.Range(0, rows).Single(i => Native.GetSubMenu(menu, i) is not 0 and var choices && Native.GetMenuItemID(choices, 0) == first);
        Choose(strip, fromBottom: rows - 1 - row);
        return Native.GetSubMenu(menu, row);
    }

    /// <summary>Only one menu may be open, otherwise nobody knows which one this is.</summary>
    private static nint MainMenu(RunningStrip strip) => RunningStrip.Send(strip.Find(MenuClass), GetMenu);

    private static bool Is(uint state, nint menu, int item) => (Native.GetMenuState(menu, item, Native.MF_BYPOSITION) & state) != 0;

    private static void Highlight(RunningStrip strip, nint choices, int item) => RunningStrip.WaitUntil(() =>
    {
        if (!Is(Highlighted, choices, item)) Press(strip, Down);
        Thread.Sleep(100);
        return Is(Highlighted, choices, item);
    });

    [ServerFact]
    public void Looks_can_be_tried_and_chosen_one_after_another_in_one_open_menu()
    {
        using var taskbar = new FakeTaskbar();
        var settings = new AppSettings { DiskOffered = true };
        using var strip = new RunningStrip(settings);
        OpenMenu(strip);
        int normal = strip.Place.Width;
        nint menu = MainMenu(strip), widths = OpenChoices(strip, MenuCommand.Width);
        Highlight(strip, widths, (int)StripWidth.Wide);
        RunningStrip.WaitUntil(() => strip.Place.Width > normal);
        Assert.Equal(StripWidth.Normal, settings.Width);

        Press(strip, Enter);
        RunningStrip.WaitUntil(() => settings.Width == StripWidth.Wide && Is(Native.MF_CHECKED, widths, (int)StripWidth.Wide) && !Is(Native.MF_CHECKED, widths, (int)StripWidth.Normal));
        Click(strip, widths, (int)StripWidth.Narrow);
        RunningStrip.WaitUntil(() => settings.Width == StripWidth.Narrow && strip.Place.Width < normal && Is(Native.MF_CHECKED, widths, (int)StripWidth.Narrow));

        // Still in the same menu. This look has no graph, so its types turn gray.
        Press(strip, Escape);
        RunningStrip.WaitUntil(() => !Native.GetMenuItemRect(0, widths, 0, out _));
        nint looks = OpenChoices(strip, MenuCommand.Style);
        Click(strip, looks, (int)StripStyle.Columns);
        int graphs = Enumerable.Range(0, Native.GetMenuItemCount(menu)).Single(i => Native.GetSubMenu(menu, i) is not 0 and var choices && Native.GetMenuItemID(choices, 0) == MenuCommand.Graph);
        RunningStrip.WaitUntil(() => settings.Style == StripStyle.Columns && (Native.GetMenuState(menu, graphs, Native.MF_BYPOSITION) & Native.MF_GRAYED) != 0);

        // Nothing is chosen any more, so the last choice comes back.
        int chosen = strip.Place.Width;
        Highlight(strip, looks, (int)StripStyle.Big);
        RunningStrip.WaitUntil(() => strip.Place.Width != chosen);
        RunningStrip.WaitUntil(() =>
        {
            if (strip.Find(MenuClass) != 0) Press(strip, Escape);
            Thread.Sleep(100);
            return strip.Find(MenuClass) == 0;
        });
        RunningStrip.WaitUntil(() => strip.Place.Width == chosen);
        Assert.Equal((StripWidth.Narrow, StripStyle.Columns), (settings.Width, settings.Style));
        Assert.Equal(StripStyle.Columns, SettingsStore.Load().Style);
    }

    private static int LooksRow(nint item, int first) =>
        Enumerable.Range(0, Native.GetMenuItemCount(item)).Single(row => Native.GetSubMenu(item, row) is not 0 and var choices && Native.GetMenuItemID(choices, 0) == first);

    /// <summary>Opens a submenu of the submenu that is open now.</summary>
    private static nint OpenLooks(RunningStrip strip, nint item, int first)
    {
        int row = LooksRow(item, first);
        Highlight(strip, item, row);
        Press(strip, Enter);
        return Native.GetSubMenu(item, row);
    }

    /// <summary>The looks of an item are one level deeper and work in the same way.</summary>
    [ServerFact]
    public void An_item_gets_a_look_of_its_own_in_the_open_menu()
    {
        using var taskbar = new FakeTaskbar();
        var settings = new AppSettings { DiskOffered = true };
        using var strip = new RunningStrip(settings);
        OpenMenu(strip);
        int normal = strip.Place.Width;
        nint item = OpenChoices(strip, MenuCommand.Entry(1, MenuCommand.Show)), widths = OpenLooks(strip, item, MenuCommand.Entry(1, MenuCommand.OwnWidth));
        int wide = 1 + (int)StripWidth.Wide, narrow = 1 + (int)StripWidth.Narrow;
        Highlight(strip, widths, wide);
        RunningStrip.WaitUntil(() => strip.Place.Width > normal);
        Assert.Null(settings.Entries[1].Width);
        Press(strip, Enter);
        RunningStrip.WaitUntil(() => settings.Entries[1].Width == StripWidth.Wide && Is(Native.MF_CHECKED, widths, wide) && !Is(Native.MF_CHECKED, widths, 0));
        Click(strip, widths, narrow);
        RunningStrip.WaitUntil(() => settings.Entries[1].Width == StripWidth.Narrow && strip.Place.Width < normal);
        Click(strip, widths, 0);
        RunningStrip.WaitUntil(() => settings.Entries[1].Width is null && strip.Place.Width == normal && Is(Native.MF_CHECKED, widths, 0));

        // Still in the same menu. Without a graph its type has no effect.
        Press(strip, Escape);
        RunningStrip.WaitUntil(() => !Native.GetMenuItemRect(0, widths, 0, out _));
        nint contents = OpenLooks(strip, item, MenuCommand.Entry(1, MenuCommand.Mode));
        Click(strip, contents, (int)DisplayMode.Number);
        RunningStrip.WaitUntil(() => settings.Entries[1].Mode == DisplayMode.Number && Is(Native.MF_GRAYED, item, LooksRow(item, MenuCommand.Entry(1, MenuCommand.OwnGraph))));
        Assert.Equal(["cpu", "gpu", "ram"], settings.Entries.Select(entry => entry.Id));
        for (int level = 0; level < 3; level++) Press(strip, Escape);
        RunningStrip.WaitUntil(() => strip.Find(MenuClass) == 0);
        Assert.Equal(DisplayMode.Number, SettingsStore.Load().Entries[1].Mode);
    }

    /// <summary>At the edge of the screen the submenus have no room beside each other, so one of them can cover the dots by which the items are dragged.</summary>
    [ServerFact]
    public void A_click_on_a_look_that_covers_the_menu_drags_nothing()
    {
        using var taskbar = new FakeTaskbar();
        using var marks = new MenuMarks(1);
        int covered = 0;
        foreach (var language in (Language[])[Language.English, Language.French]) // their menus are not equally wide
        {
            var settings = new AppSettings { DiskOffered = true, Placement = StripPlacement.Horizontal, Language = language };
            using var strip = new RunningStrip(settings, screens: new() { All = [.. Screens.All()] }, activeWindow: () => 0);
            OpenMenu(strip);
            nint menu = MainMenu(strip), item = OpenChoices(strip, MenuCommand.Entry(0, MenuCommand.Show)), looks = OpenLooks(strip, item, MenuCommand.Entry(0, MenuCommand.OwnStyle));
            for (int choice = 1; choice < Native.GetMenuItemCount(looks); choice++)
            {
                Rect place = default, below = default;
                RunningStrip.WaitUntil(() => Native.GetMenuItemRect(0, looks, choice, out place));
                var corner = new Point(place.Left + 3, (place.Top + place.Bottom) / 2);
                if (!Enumerable.Range(0, 3).Any(row => Native.GetMenuItemRect(0, menu, row, out below) && below.Contains(corner) && corner.X < below.Left + marks.GripReach)) continue;
                covered++;
                Click(strip, looks, choice, fromLeft: 3);
                RunningStrip.WaitUntil(() => (int?)settings.Entries[0].Style == choice - 1);
                Assert.Equal(["cpu", "gpu", "ram"], settings.Entries.Select(entry => entry.Id));
            }
            for (int level = 0; level < 3; level++) Press(strip, Escape);
            RunningStrip.WaitUntil(() => strip.Find(MenuClass) == 0);
        }
        Assert.NotEqual(0, covered);
    }

    /// <summary>Dragging writes the rows again, so the submenus with the looks are other ones than at the beginning.</summary>
    [ServerFact]
    public void An_item_can_be_dragged_by_its_dots_and_then_get_a_look()
    {
        using var taskbar = new FakeTaskbar();
        var settings = new AppSettings { DiskOffered = true };
        using var strip = new RunningStrip(settings);
        OpenMenu(strip);
        nint menu = MainMenu(strip), window = strip.Find(MenuClass);
        void Mouse(uint message, int row, nint buttons)
        {
            Rect place = default;
            RunningStrip.WaitUntil(() => Native.GetMenuItemRect(0, menu, row, out place));
            Native.PostMessageW(window, message, buttons, (nint)(uint)((place.Top + place.Bottom) / 2 << 16 | place.Left + 3 & 0xFFFF));
        }
        Mouse(Native.WM_LBUTTONDOWN, 0, LeftButton);
        Mouse(Native.WM_MOUSEMOVE, 2, LeftButton);
        RunningStrip.WaitUntil(() => settings.Entries.Select(entry => entry.Id).SequenceEqual(["gpu", "ram", "cpu"]));
        Mouse(Native.WM_LBUTTONUP, 2, 0);
        nint item = OpenChoices(strip, MenuCommand.Entry(2, MenuCommand.Show)), looks = OpenLooks(strip, item, MenuCommand.Entry(2, MenuCommand.OwnStyle));
        Click(strip, looks, 1 + (int)StripStyle.Big);
        RunningStrip.WaitUntil(() => settings.Find("cpu")!.Style == StripStyle.Big && Is(Native.MF_CHECKED, looks, 1 + (int)StripStyle.Big));
        for (int level = 0; level < 3; level++) Press(strip, Escape);
        RunningStrip.WaitUntil(() => strip.Find(MenuClass) == 0);
    }

    /// <param name="fromLeft">Of the row. By default it is its middle.</param>
    private static void Click(RunningStrip strip, nint choices, int item, int? fromLeft = null)
    {
        Rect place = default;
        RunningStrip.WaitUntil(() => Native.GetMenuItemRect(0, choices, item, out place)); // it can still be opening
        nint at = (nint)(uint)((place.Top + place.Bottom) / 2 << 16 | (fromLeft is { } left ? place.Left + left : (place.Left + place.Right) / 2) & 0xFFFF);
        nint window = strip.Find(MenuClass);
        Native.PostMessageW(window, Native.WM_LBUTTONDOWN, LeftButton, at);
        Native.PostMessageW(window, Native.WM_LBUTTONUP, 0, at);
    }

    /// <summary>The looks are tried on the strip, and with some of them it is larger than with the one it had.</summary>
    [ServerTheory]
    [InlineData(StripPlacement.Horizontal, 0, false)]
    [InlineData(StripPlacement.Vertical, 0, false)]
    [InlineData(StripPlacement.Vertical, 0, true)]
    [InlineData(StripPlacement.Vertical, 300, true)] // enough room for a submenu on both sides
    public void Neither_the_menu_nor_its_choices_cover_the_strip(StripPlacement placement, int fromEdge, bool atTop)
    {
        using var taskbar = new FakeTaskbar();
        var settings = new AppSettings { Placement = placement, Style = StripStyle.Columns, Width = StripWidth.Wide, DiskOffered = true }; // no disk comes while the menu is open
        using var strip = new RunningStrip(settings, screens: new() { All = [.. Screens.All()] }, activeWindow: () => 0);
        RunningStrip.WaitUntil(() => strip.IsVisible);
        var hand = new Point(strip.Place.Left + 5, strip.Place.Top + 5);
        var target = new Point(hand.X - fromEdge, atTop ? 5 : hand.Y);
        strip.Press(hand);
        strip.MoveTo(new((hand.X + target.X) / 2, (hand.Y + target.Y) / 2));
        strip.MoveTo(target);
        strip.Release(target);
        int before = strip.Place.Height;

        OpenMenu(strip);
        nint menu = MainMenu(strip), looks = OpenChoices(strip, MenuCommand.Style);
        Highlight(strip, looks, (int)StripStyle.Overlay); // the highest one
        RunningStrip.WaitUntil(() => strip.Place.Height > before);
        var place = strip.Place;
        foreach (nint shown in (nint[])[menu, looks])
            for (int item = 0; item < Native.GetMenuItemCount(shown); item++)
            {
                Rect row = default;
                RunningStrip.WaitUntil(() => Native.GetMenuItemRect(0, shown, item, out row)); // it can still be opening
                Assert.True(row.Right <= place.Left || row.Left >= place.Right || row.Bottom <= place.Top || row.Top >= place.Bottom, $"Row {item} {row} covers the strip {place}.");
            }
        Press(strip, Escape);
        Press(strip, Escape);
        RunningStrip.WaitUntil(() => strip.Find(MenuClass) == 0);
    }

    /// <summary>A taskbar at a side would have only numbers, and another size. Here nobody sees it, so it does not matter where it is.</summary>
    [ServerFact]
    public void Without_a_taskbar_the_menu_is_the_one_of_a_floating_strip()
    {
        using var taskbar = new FakeTaskbar();
        taskbar.Turn(side: true);
        taskbar.Show(false);
        using var strip = new RunningStrip(new() { DiskOffered = true }, screens: new() { All = [.. Screens.All()] }, activeWindow: () => 0);
        OpenMenu(strip);
        nint menu = MainMenu(strip);
        nint places = Enumerable.Range(0, Native.GetMenuItemCount(menu)).Select(i => Native.GetSubMenu(menu, i)).Single(choices => choices != 0 && Native.GetMenuItemID(choices, 0) == MenuCommand.Placement);
        Assert.Equal([true, true, true, false, false], Enumerable.Range(0, 5).Select(i => Is(Native.MF_GRAYED, places, i)));
        nint looks = OpenChoices(strip, MenuCommand.Style);
        int before = strip.Place.Height;
        Highlight(strip, looks, (int)StripStyle.Overlay); // the highest one
        RunningStrip.WaitUntil(() => strip.Place.Height > before);
        Assert.True(Native.GetMenuItemRect(0, menu, Native.GetMenuItemCount(menu) - 1, out var last));
        Assert.InRange(strip.Place.Top - last.Bottom, 0, 20); // right above the strip
        Press(strip, Escape);
        Press(strip, Escape);
        RunningStrip.WaitUntil(() => strip.Find(MenuClass) == 0);
    }

    [ServerFact]
    public void The_menu_takes_the_strip_off_the_taskbar()
    {
        using var taskbar = new FakeTaskbar();
        var settings = new AppSettings();
        using var strip = new RunningStrip(settings);
        OpenMenu(strip);
        Highlight(strip, OpenChoices(strip, MenuCommand.Placement), (int)StripPlacement.Vertical);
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
        Choose(strip, fromBottom: 4); // Report a problem, above the version, the check for updates, Support CRG Monitor and Exit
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

    /// <summary>Opens the window with a report and closes it at the end. No browser is opened, that would leave a window on the screen.</summary>
    private static void WithReport(MenuTexts texts, Action<nint, ConcurrentQueue<string>> test)
    {
        var pages = new ConcurrentQueue<string>();
        var thread = new Thread(() => ReportDialog.Show(0, texts, "The report", "The title", pages.Enqueue));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        nint window = 0;
        RunningStrip.WaitUntil(() => (window = FindWindowExW(0, 0, DialogClass, ReportDialog.Title(texts))) != 0 && Native.IsWindowVisible(window));
        try { test(window, pages); }
        finally { Native.PostMessageW(window, Native.WM_COMMAND, ReportDialog.CloseId, 0); }
        Assert.True(thread.Join(5000));
    }

    [ServerFact]
    public void All_texts_around_the_report_fit_in_every_language()
    {
        foreach (var language in Enum.GetValues<Language>())
        {
            var texts = MenuTexts.For(language);
            WithReport(texts, (window, _) =>
            {
                void Fits(int id, string text, int edge, int lines)
                {
                    nint control = Native.GetDlgItem(window, id);
                    Assert.True(Native.GetWindowRect(control, out var place));
                    int needed = TextWidth(text, font: SendMessageW(control, GetFont, 0, 0)) + 2 * edge;
                    // A word that does not fit at the end of a line leaves some of it empty.
                    Assert.True(needed <= place.Width * (lines - (lines - 1) * 0.15), $"{language}: \"{text}\" needs {needed} pixels and has {lines} x {place.Width}");
                }
                Fits(ReportDialog.QuestionId, texts.WhatFails, edge: 0, lines: 1);
                Fits(ReportDialog.NoteId, texts.SendNote, edge: 0, lines: 2);
                foreach (var (id, text) in ((int, string)[])[(ReportDialog.SendId, texts.SendToGitHub), (ReportDialog.CopyId, texts.Copy), (ReportDialog.CloseId, texts.Close)])
                    Fits(id, text, ButtonEdge, lines: 1);
            });
        }
    }

    [ServerFact]
    public void A_message_can_be_written_to_the_report_and_sent_or_copied_with_it() => WithReport(MenuTexts.For(Language.English), (window, pages) =>
    {
        Native.PostMessageW(window, Native.WM_COMMAND, ReportDialog.SendId, 0);
        RunningStrip.WaitUntil(() => pages.Count == 1);
        Assert.Equal(Issue.Address("The title", Issue.Body("", "The report")), pages.Last());

        Native.SetDlgItemTextW(window, ReportDialog.MessageId, "It is gone.\r\nČo teraz?");
        Native.PostMessageW(window, Native.WM_COMMAND, ReportDialog.SendId, 0);
        RunningStrip.WaitUntil(() => pages.Count == 2);
        Assert.Equal(Issue.Address("The title", Issue.Body("It is gone.\nČo teraz?", "The report")), pages.Last());
        Assert.True(Native.IsWindowVisible(window)); // somebody without an account can still copy it

        Native.PostMessageW(window, Native.WM_COMMAND, ReportDialog.CopyId, 0);
        RunningStrip.WaitUntil(() => ClipboardText() == "It is gone.\r\nČo teraz?\r\n\r\nThe report");
    });

    /// <summary>Windows opens no address that long, so the person pastes the text into an empty issue.</summary>
    [ServerFact]
    public void A_message_too_long_for_an_address_is_copied_and_the_window_says_so() => WithReport(MenuTexts.For(Language.English), (window, pages) =>
    {
        string message = string.Concat(Enumerable.Repeat("Температура. ", 60)).Trim();
        Native.SetDlgItemTextW(window, ReportDialog.MessageId, message);
        Native.PostMessageW(window, Native.WM_COMMAND, ReportDialog.SendId, 0);
        RunningStrip.WaitUntil(() => OwnedDialog(window) != 0);
        Assert.Empty(pages); // first the person has to know what to do there
        RunningStrip.WaitUntil(() => ClipboardText()?.ReplaceLineEndings("\n") == Issue.Body(message, "The report"));
        Native.PostMessageW(OwnedDialog(window), Native.WM_COMMAND, CancelId, 0);
        RunningStrip.WaitUntil(() => pages.Count == 1);
        Assert.Equal(Issue.Address("The title", ""), pages.Last());
    });

    private static int TextWidth(string text, nint font)
    {
        nint dc = Native.CreateCompatibleDC(0), original = Native.SelectObject(dc, font);
        Native.GetTextExtentPoint32W(dc, text, text.Length, out var size);
        Native.SelectObject(dc, original);
        Native.DeleteDC(dc);
        return size.Width;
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
    private static partial nint GetClipboardData(uint format);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint after, string className, string? title);
    [LibraryImport("user32")]
    private static partial nint SendMessageW(nint window, uint message, nint wParam, nint lParam);
}
