namespace CrgMonitor.Core;

/// <summary>A part of the taskbar in pixels from its left end, or from the top one when it is at a side of the screen.</summary>
public readonly record struct Stretch(int Start, int End)
{
    public int Length => End - Start;

    /// <summary>Returns where a strip of the given length starts in this free part.</summary>
    /// <param name="taskbar">The length of the whole taskbar.</param>
    public int Place(StripPlacement placement, int length, int taskbar) => Math.Max(0, placement switch
    {
        StripPlacement.TaskbarStart => Start,
        StripPlacement.TaskbarCenter => Math.Max(Start, Math.Min((taskbar - length) / 2, End - length)),
        _ => End - length,
    });
}

/// <summary>Finds the free part of the taskbar for the strip.</summary>
public static class TaskbarSpace
{
    /// <summary>
    /// How much closer to the middle a place has to be to win over one closer to the clock, as a share of the taskbar.
    /// Next to icons in the middle both sides are equally far, and the strip would jump with every new icon.
    /// </summary>
    private const int CenterTolerance = 20;

    /// <summary>
    /// Returns the free part closest to where the user wants the strip. When the strip does not fit anywhere,
    /// it is the place next to the clock, where it covers as little as possible.
    /// </summary>
    /// <param name="length">Of the whole taskbar.</param>
    /// <param name="taken">Where its buttons are, in any order.</param>
    /// <param name="clock">Where the icons next to the clock start. The strip is never behind them.</param>
    /// <param name="least">The smallest possible length of the strip.</param>
    public static Stretch Find(StripPlacement placement, int length, IEnumerable<Stretch> taken, int clock, int least)
    {
        Stretch? best = null;
        int from = 0;
        foreach (var next in taken.Where(one => one.Start < clock).OrderBy(one => one.Start).Append(new(clock, clock)))
        {
            var free = new Stretch(from, next.Start);
            if (free.Length >= least && (best is not { } other || IsBetter(free, other))) best = free;
            from = Math.Max(from, next.End);
        }
        return best ?? new(clock - least, clock);

        // The free parts come from the start to the clock.
        bool IsBetter(Stretch later, Stretch earlier) => placement switch
        {
            StripPlacement.TaskbarStart => false,
            StripPlacement.TaskbarCenter => Distance(later) <= Distance(earlier) + length / CenterTolerance,
            _ => true,
        };
        int Distance(Stretch free) => Math.Abs(free.Place(placement, least, length) + least / 2 - length / 2);
    }
}
