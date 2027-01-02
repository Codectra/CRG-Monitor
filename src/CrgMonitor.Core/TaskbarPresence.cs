namespace CrgMonitor.Core;

/// <summary>
/// Decides when the strip has to do without a taskbar. Explorer can need a while to show its own, and when another program
/// replaces it, Explorer sometimes shows it again for a moment. Neither may move the strip.
/// </summary>
public sealed class TaskbarPresence
{
    public const int GoneMs = 3000, BackMs = 1000;

    private bool _shown = true;
    private long _since;

    public bool IsGone { get; private set; }

    /// <param name="shown">Whether there is a taskbar to see now.</param>
    /// <param name="now">In milliseconds.</param>
    public void Update(bool shown, long now)
    {
        if (shown != _shown) (_shown, _since) = (shown, now);
        if (now - _since >= (shown ? BackMs : GoneMs)) IsGone = !shown;
    }
}
