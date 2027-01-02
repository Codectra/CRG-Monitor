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
        strip.Post(Native.WM_POWERBROADCAST, Native.PBT_APMRESUMEAUTOMATIC);
        strip.Post(SettingChange);
        strip.Post(DisplayChange);
        strip.Settle();
        Assert.True(IsNextToTheTray(strip, taskbar));

        strip.Close();
        Assert.Equal(0, strip.Window);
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
        strip.Settle();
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
            strip.Post(created);
            strip.Settle();
        }
        for (int i = 0; i < 5; i++) Restart();
        var before = Resources.Count();
        for (int i = 0; i < 100; i++) Restart();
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
            strip.Post(Native.WM_TIMER);
            strip.Settle();
        }
        Assert.Equal((1, 0), (on, off));
        AssertNoErrors();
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
            strip.Post(Native.WM_TIMER);
            strip.Settle();
            Assert.Equal(window, strip.Window);
        }
        strip.Post(Native.WM_TIMER);
        strip.Settle();
        Assert.Equal(window, strip.Window);
        strip.Post(Native.RegisterWindowMessageW("TaskbarCreated"));
        RunningStrip.WaitUntil(IsAboveTheClock);
        AssertNoErrors();
    }

    [Fact]
    public void A_floating_strip_can_be_dragged_anywhere_and_stays_there()
    {
        Directory.CreateDirectory(TestSetup.Folder);
        File.Delete(TestSetup.Settings);
        var settings = new AppSettings { Placement = StripPlacement.Horizontal };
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
        strip.Post(Native.WM_TIMER);
        strip.Settle();
        Assert.Equal(after, strip.Place);
        AssertNoErrors();
    }

    [Fact]
    public void Close_to_a_corner_it_jumps_into_it_and_never_leaves_the_screen()
    {
        using var strip = new RunningStrip(new() { Placement = StripPlacement.Vertical }, screens: new() { All = [FakeScreens.Main] });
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
        var settings = new AppSettings { Placement = StripPlacement.Horizontal };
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
        strip.Post(Native.WM_TIMER);
        strip.Settle();
        Assert.Equal((MainWork.Right - 8, MainWork.Top + 8, start.Height), (strip.Place.Right, strip.Place.Top, strip.Place.Height));

        screens.All = [FakeScreens.Main, FakeScreens.Second];
        strip.Post(Native.WM_TIMER);
        strip.Settle();
        Assert.Equal(there, strip.Place);

        screens.All = []; // all of them are off
        strip.Post(Native.WM_TIMER);
        strip.Settle();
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
        settings.Placement = StripPlacement.Taskbar;
        RunningStrip.WaitUntil(() => IsNextToTheTray(strip, taskbar));
        AssertNoErrors();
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
    [InlineData(1, 6000, false)]
    [InlineData(1, 6001, true)]
    [InlineData(5, 10_000, false)]
    [InlineData(5, 10_001, true)]
    public void Values_disappear_when_the_measuring_stops(int refreshSeconds, long age, bool old) =>
        Assert.Equal(old, StripWindow.IsTooOld(age, refreshSeconds));
}
