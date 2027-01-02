using CrgMonitor;

/// <summary>Real questions to UI Automation, but about a pretend taskbar.</summary>
public class TaskbarReaderTests
{
    private static Rect On(FakeTaskbar taskbar, int start, int length)
    {
        var (from, to) = (taskbar.At(start), taskbar.At(start + length));
        return from.Y == to.Y ? new(from.X, from.Y, to.X, from.Y + taskbar.BarHeight) : new(from.X, from.Y, from.X + taskbar.BarHeight, to.Y);
    }

    private static bool Knows(TaskbarReader reader, params TaskbarButton[] buttons) =>
        reader.Latest is { } latest && latest.All.OrderBy(button => button.Place.Left + button.Place.Top).SequenceEqual(buttons);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Finds_the_buttons_and_notices_a_new_one(bool side)
    {
        using var taskbar = new FakeTaskbar();
        taskbar.Destroy();
        taskbar.Create(side: side);
        taskbar.AddButton(100, 50);
        taskbar.AddButton(2450, 40, byTheClock: true);
        int changes = 0;
        using var reader = new TaskbarReader(FakeTaskbar.ClassName, () => Interlocked.Increment(ref changes)) { IsWanted = true };
        TaskbarButton first = new(On(taskbar, 100, 50), false), clock = new(On(taskbar, 2450, 40), true);
        RunningStrip.WaitUntil(() => Knows(reader, first, clock));
        Assert.Equal(1, changes);

        nint added = taskbar.AddButton(300, 60);
        reader.LookAgain();
        RunningStrip.WaitUntil(() => Knows(reader, first, new(On(taskbar, 300, 60), false), clock), seconds: 3);
        taskbar.RemoveButton(added);
        reader.LookAgain();
        RunningStrip.WaitUntil(() => Knows(reader, first, clock), seconds: 3);
        Assert.Equal(3, changes);
    }

    [Fact]
    public void Leaves_explorer_alone_while_nobody_needs_it()
    {
        using var taskbar = new FakeTaskbar();
        taskbar.AddButton(100, 50);
        using var reader = new TaskbarReader(FakeTaskbar.ClassName, () => { });
        reader.LookAgain();
        Thread.Sleep(500);
        Assert.Null(reader.Latest);
        reader.IsWanted = true;
        RunningStrip.WaitUntil(() => reader.Latest is not null);
    }

    [Fact]
    public void Waits_for_a_taskbar_and_for_its_buttons()
    {
        using var taskbar = new FakeTaskbar();
        taskbar.Destroy();
        using var reader = new TaskbarReader(FakeTaskbar.ClassName, () => { }) { IsWanted = true };
        Thread.Sleep(200);
        Assert.Null(reader.Latest);
        taskbar.Create();
        RunningStrip.WaitUntil(() => Knows(reader));
        taskbar.AddButton(100, 50); // and nobody says anything
        RunningStrip.WaitUntil(() => Knows(reader, new TaskbarButton(On(taskbar, 100, 50), false)), seconds: 4);
        reader.Forget();
        Assert.Null(reader.Latest);
        RunningStrip.WaitUntil(() => reader.Latest is not null);
    }

    [Fact]
    public void Ends_quickly_and_leaves_nothing_behind()
    {
        using var taskbar = new FakeTaskbar();
        taskbar.AddButton(100, 50);
        void Once()
        {
            using var reader = new TaskbarReader(FakeTaskbar.ClassName, () => { }) { IsWanted = true };
            RunningStrip.WaitUntil(() => reader.Latest is not null);
        }
        Once();
        var before = Resources.Count();
        for (int i = 0; i < 10; i++) Once();
        var after = Resources.Count();
        Assert.InRange(after.Gdi, 0, before.Gdi + 5);
        Assert.InRange(after.User, 0, before.User + 5);
    }
}
