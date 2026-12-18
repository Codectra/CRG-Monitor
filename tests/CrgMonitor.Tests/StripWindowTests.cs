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
