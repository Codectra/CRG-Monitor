using System.Diagnostics;
using CrgMonitor;

/// <summary>Real questions to UI Automation, but about a pretend taskbar.</summary>
public class TaskbarReaderTests
{
    private static TaskbarButton On(FakeTaskbar taskbar, int start, int length, bool byTheClock = false)
    {
        var (from, to) = (taskbar.At(start), taskbar.At(start + length));
        return new(from.Y == to.Y ? new(from.X, from.Y, to.X, from.Y + taskbar.BarHeight) : new(from.X, from.Y, from.X + taskbar.BarHeight, to.Y), byTheClock);
    }

    /// <summary>The given buttons and the Start button before them.</summary>
    private static bool Knows(TaskbarReader reader, FakeTaskbar taskbar, params TaskbarButton[] buttons) =>
        reader.Latest is { } latest && latest.All.OrderBy(button => button.Place.Left + button.Place.Top).SequenceEqual([On(taskbar, 0, FakeTaskbar.StartLength), .. buttons]);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Finds_the_buttons_and_notices_a_new_one(bool side)
    {
        using var taskbar = new FakeTaskbar();
        taskbar.Turn(side);
        taskbar.AddButton(100, 50);
        taskbar.AddButton(2450, 40, byTheClock: true);
        int changes = 0;
        using var reader = new TaskbarReader(FakeTaskbar.ClassName, () => Interlocked.Increment(ref changes)) { IsWanted = true };
        TaskbarButton first = On(taskbar, 100, 50), clock = On(taskbar, 2450, 40, byTheClock: true);
        RunningStrip.WaitUntil(() => Knows(reader, taskbar, first, clock) && changes == 1);

        nint added = taskbar.AddButton(300, 60);
        reader.LookAgain();
        RunningStrip.WaitUntil(() => Knows(reader, taskbar, first, On(taskbar, 300, 60), clock) && changes == 2);
        taskbar.RemoveButton(added);
        reader.LookAgain();
        RunningStrip.WaitUntil(() => Knows(reader, taskbar, first, clock) && changes == 3);
    }

    /// <summary>Without a hint it asks only after ten seconds.</summary>
    [Fact]
    public void A_hint_brings_an_answer_right_away_also_when_nothing_has_moved_for_a_while()
    {
        using var taskbar = new FakeTaskbar();
        using var reader = new TaskbarReader(FakeTaskbar.ClassName, () => { }) { IsWanted = true };
        RunningStrip.WaitUntil(() => reader.IsAtRest);
        taskbar.AddButton(300, 60);
        Thread.Sleep(1500);
        Assert.True(Knows(reader, taskbar));
        reader.LookAgain();
        RunningStrip.WaitUntil(() => Knows(reader, taskbar, On(taskbar, 300, 60)), seconds: 5);
    }

    [Fact]
    public void Leaves_explorer_alone_while_nobody_needs_it()
    {
        using var taskbar = new FakeTaskbar();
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
        taskbar.Create(ready: false);
        RunningStrip.WaitUntil(() => reader.Latest is { All.Length: 0 });
        taskbar.AddButton(0, FakeTaskbar.StartLength); // and nobody says anything
        RunningStrip.WaitUntil(() => Knows(reader, taskbar), seconds: 5);

        taskbar.Destroy();
        reader.Forget();
        Thread.Sleep(200);
        Assert.Null(reader.Latest);
    }

    /// <summary>A taskbar that hides itself may say nothing about its buttons, but they come back where they were.</summary>
    [Fact]
    public void Buttons_that_disappear_all_at_once_are_still_remembered()
    {
        using var taskbar = new FakeTaskbar(ready: false);
        nint start = taskbar.AddButton(0, FakeTaskbar.StartLength);
        using var reader = new TaskbarReader(FakeTaskbar.ClassName, () => { }) { IsWanted = true };
        RunningStrip.WaitUntil(() => reader.IsAtRest);
        taskbar.RemoveButton(start);
        reader.LookAgain();
        Thread.Sleep(1000);
        Assert.True(Knows(reader, taskbar));

        // With another size they are of no use.
        taskbar.Turn(side: true);
        reader.LookAgain();
        RunningStrip.WaitUntil(() => reader.Latest is { All.Length: 0 });
    }

    [Fact]
    public void Ends_quickly()
    {
        using var taskbar = new FakeTaskbar();
        for (int i = 0; i < 5; i++)
        {
            var reader = new TaskbarReader(FakeTaskbar.ClassName, () => { }) { IsWanted = true };
            RunningStrip.WaitUntil(() => reader.Latest is not null);
            var time = Stopwatch.StartNew();
            reader.Dispose();
            Assert.InRange(time.ElapsedMilliseconds, 0, 900); // later it would have given up waiting
        }
    }
}
