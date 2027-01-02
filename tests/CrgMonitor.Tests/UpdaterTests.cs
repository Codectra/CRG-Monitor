using CrgMonitor;

/// <summary>When the strip looks for a new version. The processes are real but harmless, they only end with the given code.</summary>
public class UpdaterTests
{
    private const long Minute = 60_000, Hour = 60 * Minute, Start = 5_000_000;

    private static readonly Version New = new(1, 1, 0);

    private readonly List<string> _started = [];
    private Version? _file;
    private string _command = "/c exit 0";

    private Updater Create() => new(argument =>
    {
        _started.Add(argument);
        return _command == "" ? 0 : Native.StartProcess(Path.Combine(Environment.SystemDirectory, "cmd.exe"), _command);
    }, () => _file, Start);

    private static void Finish(Updater updater, long now, bool enabled = true) =>
        RunningStrip.WaitUntil(() =>
        {
            updater.Tick(now, enabled);
            return !updater.IsBusy;
        });

    [Fact]
    public void Looks_a_minute_after_the_start_and_then_once_a_day()
    {
        var updater = Create();
        updater.Tick(Start, true);
        updater.Tick(Start + Minute - 1, true);
        Assert.Empty(_started);
        updater.Tick(Start + Minute, true);
        Assert.Equal(["--find-update"], _started);
        Finish(updater, Start + Minute);
        updater.Tick(Start + Minute + 24 * Hour - 1, true);
        Assert.Single(_started);
        updater.Tick(Start + Minute + 24 * Hour, true);
        Assert.Equal(2, _started.Count);
    }

    [Theory]
    [InlineData("/c exit 1")]
    [InlineData("")] // the process cannot be started
    public void Tries_again_in_an_hour_when_it_fails(string command)
    {
        _command = command;
        var updater = Create();
        updater.Tick(Start + Minute, true);
        Finish(updater, Start + Minute);
        updater.Tick(Start + Minute + Hour - 1, true);
        Assert.Single(_started);
        updater.Tick(Start + Minute + Hour, true);
        Assert.Equal(2, _started.Count);
    }

    [Fact]
    public void Never_runs_two_processes_at_once()
    {
        _command = "/c ping -n 3 127.0.0.1 > nul"; // two seconds
        var updater = Create();
        updater.Tick(Start + Minute, true);
        Assert.True(updater.IsBusy);
        updater.Install(Start + Minute);
        updater.Tick(Start + 100 * Hour, true);
        Assert.Single(_started);
    }

    [Fact]
    public void Tells_about_a_change_once()
    {
        var updater = Create();
        Assert.False(updater.Tick(Start, true));
        updater.Tick(Start + Minute, true);
        _file = New;
        bool changed = false;
        RunningStrip.WaitUntil(() =>
        {
            changed = updater.Tick(Start + Minute, true);
            return !updater.IsBusy;
        });
        Assert.True(changed);
        Assert.Equal(New, updater.Available);
        Assert.False(updater.Tick(Start + Minute + 1, true));
    }

    [Fact]
    public void Remembers_a_version_found_before_the_restart()
    {
        _file = New;
        var updater = Create();
        Assert.True(updater.Tick(Start, true));
        Assert.Equal(New, updater.Available);
        Assert.Empty(_started);
    }

    [Fact]
    public void Turned_off_it_never_looks_and_shows_nothing()
    {
        _file = New;
        var updater = Create();
        updater.Tick(Start, true);
        Assert.True(updater.Tick(Start + 1, false));
        Assert.Null(updater.Available);
        updater.Tick(Start + 100 * Hour, false);
        Assert.Empty(_started);

        // Turned on again it looks right away.
        Assert.True(updater.Tick(Start + 100 * Hour + 1, true));
        Assert.Equal(["--find-update"], _started);
    }

    [Fact]
    public void A_check_that_ends_after_turning_off_shows_nothing()
    {
        var updater = Create();
        updater.Tick(Start + Minute, true);
        _file = New;
        Finish(updater, Start + Minute, enabled: false);
        Assert.Null(updater.Available);
    }

    [Fact]
    public void One_click_starts_the_update_and_a_cancelled_one_can_be_repeated()
    {
        _file = New;
        var updater = Create();
        updater.Tick(Start, true);
        updater.Install(Start + 1);
        Assert.Equal(["--update"], _started);
        Finish(updater, Start + 2);
        Assert.Equal(New, updater.Available);
        updater.Install(Start + 3);
        Assert.Equal(["--update", "--update"], _started);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Looks_at_once_when_the_user_asks_for_it(bool enabled)
    {
        var updater = Create();
        updater.Tick(Start, enabled);
        updater.Check(Start + 1);
        updater.Check(Start + 2); // it is busy
        Assert.Equal(["--check-update"], _started);
        _file = New;
        Finish(updater, Start + 3, enabled);
        Assert.Equal(enabled ? New : null, updater.Available);

        // The daily check starts to count again, and turned off it does not come back.
        updater.Tick(Start + 24 * Hour, enabled);
        Assert.Single(_started);
        updater.Tick(Start + 3 + 24 * Hour, enabled);
        Assert.Equal(enabled ? 2 : 1, _started.Count);
    }

    [Fact]
    public void A_process_gets_its_arguments_and_returns_its_code()
    {
        nint process = Native.StartProcess(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c exit 7");
        uint code = 0;
        RunningStrip.WaitUntil(() => Native.HasExited(process, out code));
        Assert.Equal(7u, code);
        Assert.True(Native.CloseHandle(process));
        Assert.Equal(0, Native.StartProcess(@"C:\does not exist.exe", ""));
    }
}
