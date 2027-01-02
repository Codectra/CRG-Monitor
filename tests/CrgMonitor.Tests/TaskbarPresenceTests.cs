public class TaskbarPresenceTests
{
    private readonly TaskbarPresence _taskbar = new();

    private bool IsGone(bool shown, long now)
    {
        _taskbar.Update(shown, now);
        return _taskbar.IsGone;
    }

    [Fact]
    public void A_taskbar_is_gone_only_after_three_seconds()
    {
        Assert.False(IsGone(shown: false, 10_000));
        Assert.False(IsGone(shown: false, 12_999));
        Assert.True(IsGone(shown: false, 13_000));
    }

    [Fact]
    public void A_short_restart_of_explorer_starts_the_time_again()
    {
        Assert.False(IsGone(shown: false, 10_000));
        Assert.False(IsGone(shown: true, 12_000));
        Assert.False(IsGone(shown: false, 12_500));
        Assert.False(IsGone(shown: false, 15_499));
        Assert.True(IsGone(shown: false, 15_500));
    }

    [Fact]
    public void A_taskbar_that_shows_itself_for_a_moment_is_still_gone()
    {
        IsGone(shown: false, 10_000);
        Assert.True(IsGone(shown: false, 13_000));
        Assert.True(IsGone(shown: true, 20_000));
        Assert.True(IsGone(shown: true, 20_999));
        Assert.True(IsGone(shown: false, 21_500));
        Assert.True(IsGone(shown: true, 22_000));
        Assert.False(IsGone(shown: true, 23_000));
    }
}
