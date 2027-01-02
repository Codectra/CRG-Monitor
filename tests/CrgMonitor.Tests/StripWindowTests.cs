using CrgMonitor;

public class StripWindowTests
{
    private const uint SettingChange = 0x1A, DisplayChange = 0x7E;

    private static void AssertNoErrors() => Assert.False(File.Exists(TestSetup.ErrorLog), File.Exists(TestSetup.ErrorLog) ? File.ReadAllText(TestSetup.ErrorLog) : "");

    private static bool IsNextToTheTray(RunningStrip strip, FakeTaskbar taskbar) =>
        strip.IsVisible && strip.Place is var place && place.Right == taskbar.TrayCorner.X && place.Top == taskbar.TrayCorner.Y && place.Height == taskbar.BarHeight && place.Width > 50;

    [Fact]
    public void The_strip_follows_the_taskbar_through_its_whole_life()
    {
        using var taskbar = new FakeTaskbar();
        using var strip = new RunningStrip(new());
        RunningStrip.WaitUntil(() => IsNextToTheTray(strip, taskbar));

        // More icons appeared next to the clock.
        taskbar.MoveTray(2200);
        RunningStrip.WaitUntil(() => IsNextToTheTray(strip, taskbar));

        taskbar.Show(false);
        RunningStrip.WaitUntil(() => !strip.IsVisible);
        taskbar.Show(true);
        RunningStrip.WaitUntil(() => IsNextToTheTray(strip, taskbar));

        // Explorer crashes, starts again with a lower taskbar and tells everyone.
        taskbar.Destroy();
        RunningStrip.WaitUntil(() => strip.Window == 0);
        taskbar.Create(height: 32);
        strip.Post(Native.RegisterWindowMessageW("TaskbarCreated"));
        RunningStrip.WaitUntil(() => IsNextToTheTray(strip, taskbar));

        // The PC wakes up, the theme and the resolution change.
        strip.Tell(Native.WM_POWERBROADCAST, Native.PBT_APMRESUMEAUTOMATIC);
        strip.Tell(SettingChange);
        strip.Tell(DisplayChange);
        Assert.True(IsNextToTheTray(strip, taskbar));

        strip.Close();
        Assert.Equal(0, strip.Window);
        AssertNoErrors();
    }

    /// <summary>Programs that replace the taskbar of Windows hide it. Without a strip there would be no menu either, so nobody could move it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_a_taskbar_the_strip_floats_until_it_is_back(bool missing)
    {
        using var taskbar = new FakeTaskbar();
        if (missing) taskbar.Destroy();
        else taskbar.Show(false);
        var settings = new AppSettings { DiskOffered = true };
        using var strip = new RunningStrip(settings);
        strip.Look();
        Assert.False(strip.IsVisible); // Explorer may only be starting.
        RunningStrip.WaitUntil(() => strip.IsVisible);
        var work = FakeScreens.Main.Work;
        var place = strip.Place;
        Assert.Equal((work.Right - ScreenEdge.Margin, work.Bottom - ScreenEdge.Margin), (place.Right, place.Bottom));

        // It can be moved like any other floating strip, and it stays there.
        strip.Press(new(place.Left + 5, place.Top + 5));
        strip.MoveTo(new(place.Left - 295, place.Top - 195));
        strip.Release(new(place.Left - 295, place.Top - 195));
        Assert.Equal((place.Left - 300, place.Top - 200), (strip.Place.Left, strip.Place.Top));
        strip.Post(Native.RegisterWindowMessageW("TaskbarCreated")); // also other programs send it
        strip.Look();
        Assert.True(strip.IsVisible);
        Assert.Equal(place.Left - 300, strip.Place.Left);

        if (missing) taskbar.Create();
        else taskbar.Show(true);
        RunningStrip.WaitUntil(() => IsNextToTheTray(strip, taskbar));
        Assert.Equal(StripPlacement.TaskbarEnd, settings.Placement);
        AssertNoErrors();
    }

    /// <summary>It is by the clock while the buttons are not known, so without waiting for them it would jump.</summary>
    [Fact]
    public void Back_on_the_taskbar_the_strip_is_at_its_place_right_away()
    {
        using var taskbar = new FakeTaskbar();
        taskbar.Show(false);
        using var strip = new RunningStrip(new() { Placement = StripPlacement.TaskbarStart, DiskOffered = true });
        RunningStrip.WaitUntil(() => strip.IsVisible);
        taskbar.Show(true);
        RunningStrip.WaitUntil(() => strip.Place.Top == taskbar.TrayCorner.Y);
        Assert.Equal(taskbar.At(FakeTaskbar.StartLength).X, strip.Place.Left);
        AssertNoErrors();
    }

    [Fact]
    public void The_strip_gets_back_in_front_of_a_taskbar_that_covered_it()
    {
        using var taskbar = new FakeTaskbar();
        using var strip = new RunningStrip(new());
        RunningStrip.WaitUntil(() => IsNextToTheTray(strip, taskbar) && taskbar.IsBehind(strip.Window));

        taskbar.Cover(strip.Window);
        Assert.False(taskbar.IsBehind(strip.Window));
        RunningStrip.WaitUntil(() => taskbar.IsBehind(strip.Window), seconds: 2);
        Assert.True(IsNextToTheTray(strip, taskbar));
        AssertNoErrors();
    }

    [Fact]
    public void The_strip_waits_for_a_taskbar_that_starts_later()
    {
        using var taskbar = new FakeTaskbar();
        taskbar.Destroy();
        using var strip = new RunningStrip(new());
        strip.Look();
        Assert.Equal(0, strip.Window);
        taskbar.Create();
        RunningStrip.WaitUntil(() => IsNextToTheTray(strip, taskbar));
    }

    [Fact]
    public void Many_new_taskbars_leave_nothing_behind()
    {
        using var taskbar = new FakeTaskbar();
        using var strip = new RunningStrip(new());
        uint created = Native.RegisterWindowMessageW("TaskbarCreated");
        void Restart()
        {
            strip.Tell(created);
            RunningStrip.WaitUntil(() => strip.IsVisible);
        }
        for (int i = 0; i < 5; i++) Restart();
        var before = Resources.Count();
        for (int i = 0; i < 40; i++) Restart();
        var after = Resources.Count();
        Assert.InRange(after.Gdi, 0, before.Gdi + 5);
        Assert.InRange(after.User, 0, before.User + 5);
        RunningStrip.WaitUntil(() => IsNextToTheTray(strip, taskbar));
    }

    [Fact]
    public void The_strip_looks_for_updates_by_itself_unless_it_is_turned_off()
    {
        // The minute after the start has already passed.
        Updater WithCount(Action started) => new(_ => { started(); return 0; }, () => null, Native.GetTickCount64() - 120_000);
        using var taskbar = new FakeTaskbar();
        int on = 0, off = 0;
        using (var strip = new RunningStrip(new(), WithCount(() => on++))) RunningStrip.WaitUntil(() => on > 0);
        using (var strip = new RunningStrip(new() { CheckForUpdates = false }, WithCount(() => off++)))
        {
            RunningStrip.WaitUntil(() => strip.IsVisible);
            strip.Look();
        }
        Assert.Equal((1, 0), (on, off));
        AssertNoErrors();
    }

    /// <summary>The strip gets the messages that Windows sends while a menu is open.</summary>
    [Fact]
    public void The_highlighted_look_is_on_the_strip_at_once_but_only_until_the_highlight_moves_away()
    {
        const uint submenu = 0x10, closed = 0xFFFF;
        using var taskbar = new FakeTaskbar();
        var settings = new AppSettings { DiskOffered = true };
        string before = settings.Serialize();
        using var strip = new RunningStrip(settings);
        RunningStrip.WaitUntil(() => strip.IsVisible);
        int Highlight(int item, uint flags = 0)
        {
            strip.Tell(Native.WM_MENUSELECT, (nint)(flags << 16 | (uint)item));
            return strip.Place.Width;
        }
        int normal = strip.Place.Width, narrow = MenuCommand.Width + (int)StripWidth.Narrow, wide = MenuCommand.Width + (int)StripWidth.Wide;
        Assert.InRange(Highlight(narrow), 1, normal - 1);
        Assert.InRange(Highlight(wide), normal + 1, 10_000);
        strip.Look(); // the values go on meanwhile
        Assert.InRange(strip.Place.Width, normal + 1, 10_000);

        foreach (var (item, flags) in new[] { (MenuCommand.Temperatures, 0u), (narrow, submenu) /* only its position is the same number */, (0, closed) })
        {
            Highlight(wide);
            Assert.Equal(normal, Highlight(item, flags));
        }
        Assert.Equal(before, settings.Serialize());
        AssertNoErrors();
    }

    /// <summary>Where the strip starts and ends on the taskbar.</summary>
    private static (int Start, int End) On(FakeTaskbar taskbar, RunningStrip strip)
    {
        var (place, corner) = (strip.Place, taskbar.At(0));
        bool side = taskbar.At(1).Y != corner.Y;
        // Across the taskbar it fills all of it.
        Assert.Equal((side ? corner.X : corner.Y, taskbar.BarHeight), side ? (place.Left, place.Width) : (place.Top, place.Height));
        return side ? (place.Top - corner.Y, place.Bottom - corner.Y) : (place.Left - corner.X, place.Right - corner.X);
    }

    [Fact]
    public void The_strip_does_not_cover_the_arrow_when_windows_gives_an_old_size_of_the_icons()
    {
        using var taskbar = new FakeTaskbar();
        taskbar.AddButton(2450, 30, byTheClock: true); // the window with the icons starts at 2500
        taskbar.AddButton(2600, 60, byTheClock: true);
        using var strip = new RunningStrip(new());
        RunningStrip.WaitUntil(() => strip.IsVisible && On(taskbar, strip).End == 2450);

        // One more icon, and only the buttons know about it.
        taskbar.AddButton(2400, 50, byTheClock: true);
        strip.Tell(SettingChange);
        RunningStrip.WaitUntil(() => On(taskbar, strip).End == 2400);
        AssertNoErrors();
    }

    /// <summary>At the start would be the Start button, and in the middle the apps.</summary>
    [Theory]
    [InlineData(StripPlacement.TaskbarStart, false)]
    [InlineData(StripPlacement.TaskbarCenter, false)]
    [InlineData(StripPlacement.TaskbarStart, true)]
    [InlineData(StripPlacement.TaskbarCenter, true)]
    public void The_strip_stays_by_the_clock_until_it_knows_where_the_buttons_are(StripPlacement placement, bool side)
    {
        using var taskbar = new FakeTaskbar(ready: false);
        taskbar.Turn(side);
        using var strip = new RunningStrip(new() { Placement = placement, DiskOffered = true });
        RunningStrip.WaitUntil(() => strip.IsVisible);
        Assert.Equal(2500, On(taskbar, strip).End);

        taskbar.AddButton(0, 300); // Explorer is ready now.
        RunningStrip.WaitUntil(() => On(taskbar, strip) is var (start, end) && (placement == StripPlacement.TaskbarStart ? start == 300 : Math.Abs(start + end - 3000) <= 1));
        AssertNoErrors();
    }

    [Theory]
    [InlineData(StripPlacement.TaskbarStart, false)]
    [InlineData(StripPlacement.TaskbarCenter, false)]
    [InlineData(StripPlacement.TaskbarEnd, false)]
    [InlineData(StripPlacement.TaskbarStart, true)]
    [InlineData(StripPlacement.TaskbarCenter, true)]
    [InlineData(StripPlacement.TaskbarEnd, true)]
    public void The_strip_is_where_the_user_wants_it_on_a_taskbar_at_any_edge(StripPlacement placement, bool side)
    {
        using var taskbar = new FakeTaskbar();
        taskbar.Turn(side);
        nint weather = taskbar.AddButton(50, 100);
        taskbar.AddButton(1100, 800);
        using var strip = new RunningStrip(new() { Placement = placement, DiskOffered = true });
        RunningStrip.WaitUntil(() => strip.IsVisible && On(taskbar, strip) is var (start, end)
            && (placement switch { StripPlacement.TaskbarStart => start == 150, StripPlacement.TaskbarCenter => start == 1900, _ => end == 2500 }));
        Assert.InRange(On(taskbar, strip) is var (from, to) ? to - from : 0, 60, 700);

        // The user turns the weather off.
        taskbar.RemoveButton(weather);
        strip.Tell(SettingChange);
        if (placement == StripPlacement.TaskbarStart) RunningStrip.WaitUntil(() => On(taskbar, strip).Start == FakeTaskbar.StartLength);
        AssertNoErrors();
    }

    [Fact]
    public void The_strip_stays_on_a_taskbar_that_moves_to_another_edge()
    {
        using var taskbar = new FakeTaskbar();
        nint apps = taskbar.AddButton(100, 500);
        using var strip = new RunningStrip(new() { DiskOffered = true });
        RunningStrip.WaitUntil(() => IsNextToTheTray(strip, taskbar));
        var before = strip.Place;

        taskbar.Turn(side: true, (apps, 100, 500));
        strip.Look();
        Assert.True(strip.IsVisible);
        var (start, end) = On(taskbar, strip);
        Assert.Equal(2500, end);
        Assert.InRange(end - start, 100, 300);

        taskbar.Turn(side: false, (apps, 100, 500));
        strip.Look();
        Assert.Equal(before, strip.Place);
        AssertNoErrors();
    }

    [Fact]
    public void Between_many_apps_the_strip_gets_shorter_and_on_a_full_taskbar_it_stays_next_to_the_clock()
    {
        using var taskbar = new FakeTaskbar();
        nint apps = taskbar.AddButton(0, 1000);
        using var strip = new RunningStrip(new() { DiskOffered = true });
        RunningStrip.WaitUntil(() => IsNextToTheTray(strip, taskbar));
        int full = strip.Place.Width;
        Thread.Sleep(2500); // Now it would look at the buttons only in several seconds, if nobody told it.

        void Fill(int until)
        {
            taskbar.MoveButton(apps, 0, until);
            strip.Tell(Native.RegisterWindowMessageW("SHELLHOOK"), 1); // an app opened a window
        }
        Fill(2500 - full + 30);
        RunningStrip.WaitUntil(() => strip.Place.Width < full, seconds: 4);
        Assert.InRange(On(taskbar, strip).Start, 2500 - full + 30, 2499);
        Assert.Equal(2500, On(taskbar, strip).End);

        Fill(2490);
        RunningStrip.WaitUntil(() => On(taskbar, strip).Start < 2490 && strip.Place.Width < full / 2 + 50);
        Assert.Equal(2500, On(taskbar, strip).End);

        Fill(1000);
        RunningStrip.WaitUntil(() => strip.Place.Width == full);
        AssertNoErrors();
    }

    /// <summary>Buttons that were read before a change must not be used after it.</summary>
    [Fact]
    public void Buttons_count_only_on_the_taskbar_on_which_they_were_found()
    {
        Rect bar = new(0, 1392, 2560, 1440), tray = new(2388, 1392, 2560, 1440);
        TaskbarButton apps = new(new(838, 1392, 1723, 1440), false), arrow = new(new(2345, 1392, 2377, 1440), true);
        Stretch Free(Rect taskbar, Rect icons, TaskbarButtons? buttons) => StripWindow.FreePart(StripPlacement.TaskbarEnd, taskbar, icons, buttons, 200);
        Assert.Equal(new Stretch(1723, 2345), Free(bar, tray, new(bar, [apps, arrow])));
        Assert.Equal(new Stretch(1723, 2388), Free(bar, tray, new(bar, [apps])));
        Assert.Equal(new Stretch(0, 2388), Free(bar, tray, null));
        // Hidden below the screen, or not any more.
        Rect hidden = new(0, 1438, 2560, 1486), hiddenTray = new(2388, 1438, 2560, 1486);
        Assert.Equal(new Stretch(1723, 2345), Free(hidden, hiddenTray, new(bar, [apps, arrow])));
        // Another resolution, or moved to the left edge. There the window with the icons can also be anywhere.
        Assert.Equal(new Stretch(0, 1748), Free(new(0, 1032, 1920, 1080), new(1748, 1032, 1920, 1080), new(bar, [apps, arrow])));
        Assert.Equal(new Stretch(0, 1200), Free(new(0, 0, 48, 1440), new(0, 1200, 48, 1440), new(bar, [apps, arrow])));
        Assert.Equal(new Stretch(0, 1440), Free(new(0, 0, 48, 1440), new(2388, 0, 2560, 48), null));
        Assert.Equal(new Stretch(0, 1440), Free(new(0, 0, 48, 1440), new(0, 1600, 48, 1700), null));
    }

    private static readonly Rect MainWork = FakeScreens.Main.Work, SecondWork = FakeScreens.Second.Work;

    private static Point Middle(Rect place) => new((place.Left + place.Right) / 2, (place.Top + place.Bottom) / 2);

    private static Point Beside(Point point, int x, int y) => new(point.X + x, point.Y + y);

    /// <summary>Takes the strip in the middle, moves it by the given distance in two steps and lets it go.</summary>
    private static void Drag(RunningStrip strip, int x, int y)
    {
        var start = Middle(strip.Place);
        strip.Press(start);
        strip.MoveTo(Beside(start, x / 2, y / 2));
        strip.MoveTo(Beside(start, x, y));
        strip.Release(Beside(start, x, y));
    }

    [Theory]
    [InlineData(StripPlacement.Horizontal)]
    [InlineData(StripPlacement.Vertical)]
    public void A_floating_strip_is_above_the_clock_and_needs_no_taskbar(StripPlacement placement)
    {
        using var strip = new RunningStrip(new() { Placement = placement });
        bool IsAboveTheClock() => strip.IsVisible && strip.Place is var place && (place.Right, place.Bottom) == (MainWork.Right - 8, MainWork.Bottom - 8);
        RunningStrip.WaitUntil(IsAboveTheClock);
        Assert.Equal(placement == StripPlacement.Vertical, strip.Place.Height > strip.Place.Width);

        // Explorer starts and crashes again.
        nint window = strip.Window;
        using (var taskbar = new FakeTaskbar())
        {
            strip.Look();
            Assert.Equal(window, strip.Window);
        }
        strip.Look();
        Assert.Equal(window, strip.Window);
        strip.Tell(Native.RegisterWindowMessageW("TaskbarCreated"));
        Assert.Equal(window, strip.Window); // it is not blinking because of that
        Assert.True(IsAboveTheClock());
        AssertNoErrors();
    }

    [Fact]
    public void A_floating_strip_can_be_dragged_anywhere_and_stays_there()
    {
        Directory.CreateDirectory(TestSetup.Folder);
        File.Delete(TestSetup.Settings);
        var settings = new AppSettings { Placement = StripPlacement.Horizontal, DiskOffered = true };
        using var strip = new RunningStrip(settings);
        RunningStrip.WaitUntil(() => strip.IsVisible);
        var before = strip.Place;
        Drag(strip, -700, -300);
        var after = strip.Place;
        Assert.Equal((before.Left - 700, before.Top - 300), (after.Left, after.Top));
        Assert.Equal((before.Width, before.Height), (after.Width, after.Height));
        Assert.Equal(settings.Spot, SettingsStore.Load().Spot);
        Assert.NotEqual(FloatingSpot.Default, settings.Spot);

        strip.MoveTo(Beside(Middle(after), 100, 100)); // nobody holds it any more
        strip.Look();
        Assert.Equal(after, strip.Place);
        AssertNoErrors();
    }

    [Fact]
    public void Close_to_a_corner_it_jumps_into_it_and_never_leaves_the_screen()
    {
        using var strip = new RunningStrip(new() { Placement = StripPlacement.Vertical, DiskOffered = true }, screens: new() { All = [FakeScreens.Main] });
        RunningStrip.WaitUntil(() => strip.IsVisible);
        var start = strip.Place;
        Drag(strip, MainWork.Left - start.Left + 15, MainWork.Top - start.Top + 15);
        Assert.Equal((MainWork.Left + 8, MainWork.Top + 8), (strip.Place.Left, strip.Place.Top));
        Drag(strip, -500, 300);
        Assert.Equal((MainWork.Left + 8, MainWork.Top + 308), (strip.Place.Left, strip.Place.Top));
        Drag(strip, 5000, 5000);
        Assert.Equal(start, strip.Place);
        AssertNoErrors();
    }

    [Fact]
    public void A_click_with_a_shaking_hand_does_not_move_it()
    {
        Directory.CreateDirectory(TestSetup.Folder);
        File.Delete(TestSetup.Settings);
        var settings = new AppSettings { Placement = StripPlacement.Horizontal, DiskOffered = true };
        using var strip = new RunningStrip(settings);
        RunningStrip.WaitUntil(() => strip.IsVisible);
        var before = strip.Place;
        Drag(strip, -3, 2);
        Assert.Equal(before, strip.Place);
        Assert.Equal(FloatingSpot.Default, settings.Spot);
        Assert.False(File.Exists(TestSetup.Settings));
    }

    [Fact]
    public void On_another_screen_it_takes_its_scaling_and_returns_to_the_main_one_when_that_is_gone()
    {
        var screens = new FakeScreens();
        var settings = new AppSettings { Placement = StripPlacement.Horizontal, DiskOffered = true };
        using var strip = new RunningStrip(settings, screens: screens);
        RunningStrip.WaitUntil(() => strip.IsVisible);
        var start = strip.Place;
        var hand = Middle(start);
        strip.Press(hand);
        hand = new(SecondWork.Right - 20, SecondWork.Top + 20);
        strip.MoveTo(hand);
        strip.MoveTo(hand); // the first one only brought it there, now its size is known
        strip.Release(hand);
        var there = strip.Place;
        Assert.Equal((SecondWork.Right - 12, SecondWork.Top + 12), (there.Right, there.Top));
        Assert.InRange(there.Height, start.Height * 1.4, start.Height * 1.6);
        Assert.Equal(FakeScreens.Second.Name, settings.Spot.Screen);

        screens.All = [FakeScreens.Main];
        strip.Look();
        Assert.Equal((MainWork.Right - 8, MainWork.Top + 8, start.Height), (strip.Place.Right, strip.Place.Top, strip.Place.Height));

        screens.All = [FakeScreens.Main, FakeScreens.Second];
        strip.Look();
        Assert.Equal(there, strip.Place);

        screens.All = []; // all of them are off
        strip.Look();
        AssertNoErrors();
    }

    [Fact]
    public void The_strip_can_leave_the_taskbar_and_come_back()
    {
        using var taskbar = new FakeTaskbar();
        var settings = new AppSettings();
        using var strip = new RunningStrip(settings);
        RunningStrip.WaitUntil(() => IsNextToTheTray(strip, taskbar));
        Drag(strip, -500, 0);
        Assert.True(IsNextToTheTray(strip, taskbar)); // there it has its place

        settings.Placement = StripPlacement.Vertical;
        RunningStrip.WaitUntil(() => strip.IsVisible && strip.Place.Bottom == MainWork.Bottom - 8 && strip.Place.Height > strip.Place.Width);
        settings.Placement = StripPlacement.Horizontal;
        RunningStrip.WaitUntil(() => strip.IsVisible && strip.Place.Bottom == MainWork.Bottom - 8 && strip.Place.Height < strip.Place.Width);
        settings.Placement = StripPlacement.TaskbarEnd;
        RunningStrip.WaitUntil(() => IsNextToTheTray(strip, taskbar));
        AssertNoErrors();
    }

    [Fact]
    public void A_strip_that_disappears_during_dragging_remembers_where_it_was()
    {
        Directory.CreateDirectory(TestSetup.Folder);
        File.Delete(TestSetup.Settings);
        var settings = new AppSettings { Placement = StripPlacement.Horizontal, DiskOffered = true };
        using var taskbar = new FakeTaskbar();
        using var strip = new RunningStrip(settings);
        RunningStrip.WaitUntil(() => strip.IsVisible);
        var hand = Middle(strip.Place);
        strip.Press(hand);
        strip.MoveTo(Beside(hand, -700, -300));
        taskbar.Destroy(); // only now, because after a while without a taskbar the strip floats anyway
        settings.Placement = StripPlacement.TaskbarEnd;
        strip.Look();
        Assert.Equal(0, strip.Window);
        Assert.NotEqual(FloatingSpot.Default, settings.Spot);
        Assert.Equal(settings.Spot, SettingsStore.Load().Spot);
        AssertNoErrors();
    }

    [Fact]
    public void A_floating_strip_hides_while_an_app_covers_its_screen_also_when_the_user_works_on_another_one()
    {
        nint active = 0;
        using var strip = new RunningStrip(new() { Placement = StripPlacement.Horizontal }, activeWindow: () => Volatile.Read(ref active));
        RunningStrip.WaitUntil(() => strip.IsVisible);
        bool IsVisibleWith(nint window)
        {
            Volatile.Write(ref active, window);
            strip.Look();
            return strip.IsVisible;
        }
        using var film = new OtherWindow(FakeScreens.Main.Area);
        using var besides = new OtherWindow(FakeScreens.Second.Area);
        using var above = new OtherWindow(new(-19900, -19900, -19000, -19200));
        film.PutBehind(above);
        Assert.True(IsVisibleWith(besides.Handle)); // that one covers only the other screen
        Assert.False(IsVisibleWith(film.Handle));
        Assert.False(IsVisibleWith(besides.Handle));
        Assert.False(IsVisibleWith(0)); // for a moment no window is active

        // Another window gets in front of the film, and then only the desktop behind it is active.
        Assert.True(IsVisibleWith(above.Handle));
        Assert.False(IsVisibleWith(film.Handle));
        above.PutBehind(film);
        Assert.False(IsVisibleWith(above.Handle));

        film.MoveToAnotherDesktop(true);
        Assert.True(IsVisibleWith(besides.Handle));
        film.MoveToAnotherDesktop(false);
        Assert.False(IsVisibleWith(film.Handle));
        Native.ShowWindow(film.Handle, Native.SW_HIDE);
        Assert.True(IsVisibleWith(besides.Handle));
        Native.ShowWindow(film.Handle, Native.SW_SHOWNOACTIVATE);
        Assert.False(IsVisibleWith(film.Handle));
        film.Dispose();
        Assert.True(IsVisibleWith(besides.Handle));
        AssertNoErrors();
    }

    [Fact]
    public void While_it_is_dragged_over_a_covered_screen_the_strip_can_be_seen()
    {
        using var film = new OtherWindow(FakeScreens.Second.Area);
        using var strip = new RunningStrip(new() { Placement = StripPlacement.Horizontal, DiskOffered = true }, activeWindow: () => film.Handle);
        RunningStrip.WaitUntil(() => strip.IsVisible);
        var hand = Middle(strip.Place);
        strip.Press(hand);
        hand = Middle(FakeScreens.Second.Area);
        strip.MoveTo(hand);
        strip.Look();
        Assert.True(strip.IsVisible);
        strip.Release(hand);
        strip.Look();
        Assert.False(strip.IsVisible);
        AssertNoErrors();
    }

    [Fact]
    public void A_screen_is_known_by_its_monitor_and_not_by_a_number_that_windows_can_give_to_another_one()
    {
        Assert.Equal(@"\\.\DISPLAY99", Screens.NameOf(@"\\.\DISPLAY99")); // without a monitor there is nothing better
        var names = Enumerable.Range(1, 16).Select(i => Screens.NameOf(@"\\.\DISPLAY" + i)).Where(name => !name.StartsWith(@"\\.\")).ToArray();
        Assert.All(names, name => Assert.StartsWith(@"\\?\DISPLAY#", name));
        Assert.Equal(names.Length, names.Distinct().Count());
    }

    [Fact]
    public void Windows_tells_about_the_real_screens()
    {
        var screens = Screens.All();
        var main = Assert.Single(screens, screen => screen.Name == "");
        Assert.Equal((0, 0), (main.Area.Left, main.Area.Top)); // so Windows defines the main one
        Assert.Equal(screens.Count, screens.Select(screen => screen.Name).Distinct().Count());
        Assert.All(screens, screen => Assert.True(screen.Monitor != 0 && screen.Dpi >= 96 && screen.Area.Width > 0
            && screen.Work.Left >= screen.Area.Left && screen.Work.Right <= screen.Area.Right && screen.Work.Top >= screen.Area.Top && screen.Work.Bottom <= screen.Area.Bottom && screen.Work.Height > 0));
    }

    [Theory]
    [InlineData(0, 0, 1920, 1080, "Game", true)]
    [InlineData(-8, -8, 1928, 1088, "Game", true)]
    [InlineData(0, 0, 1920, 1032, "Maximized window", false)]
    [InlineData(1, 0, 1920, 1080, "Game", false)]
    [InlineData(0, 0, 1920, 1080, "Windows.UI.Core.CoreWindow", false)] // the Start menu
    [InlineData(0, 0, 1920, 1080, "Progman", false)] // the desktop, which does not always belong to the program with the taskbar
    [InlineData(0, 0, 1920, 1080, "WorkerW", false)]
    public void Only_a_window_over_the_whole_screen_hides_the_strip(int left, int top, int right, int bottom, string windowClass, bool hides) =>
        Assert.Equal(hides, StripWindow.HidesTaskbar(new(left, top, right, bottom), maximized: false, new(0, 0, 1920, 1080), new(0, 0, 1920, 1032), windowClass));

    [Fact]
    public void With_an_automatically_hidden_taskbar_a_maximized_window_is_not_a_full_screen()
    {
        Rect screen = new(0, 0, 1920, 1080), window = new(-8, -8, 1928, 1088);
        Assert.False(StripWindow.HidesTaskbar(window, maximized: true, screen, workArea: screen, "Window"));
        Assert.True(StripWindow.HidesTaskbar(window, maximized: false, screen, workArea: screen, "Game"));
        Assert.True(StripWindow.HidesTaskbar(window, maximized: true, screen, workArea: new(0, 0, 1920, 1032), "Video"));
    }

    [Theory]
    [InlineData(500, 5500, false)]
    [InlineData(500, 5501, true)]
    [InlineData(5000, 10_000, false)]
    [InlineData(5000, 10_001, true)]
    public void Values_disappear_when_the_measuring_stops(int refreshMs, long age, bool old) =>
        Assert.Equal(old, StripWindow.IsTooOld(age, refreshMs));
}
