namespace CrgMonitor.Core;

/// <summary>Where the strip is. In the same order as in the menu.</summary>
public enum StripPlacement
{
    /// <summary>At the left end of the taskbar, or at the top one when the taskbar is at a side of the screen.</summary>
    TaskbarStart,
    TaskbarCenter,
    /// <summary>Next to the clock.</summary>
    TaskbarEnd,
    /// <summary>Anywhere on a screen, with the items next to each other.</summary>
    Horizontal,
    /// <summary>Anywhere on a screen, with the items below each other.</summary>
    Vertical,
}

public static class StripPlacements
{
    public static bool IsOnTaskbar(this StripPlacement placement) => placement is StripPlacement.TaskbarStart or StripPlacement.TaskbarCenter or StripPlacement.TaskbarEnd;
}

/// <summary>
/// The place of a floating strip in one direction, as the distance from the closer edge of the screen.
/// So it stays there also when its own size, the resolution or the scaling changes.
/// </summary>
/// <param name="Far">Measured from the right or the bottom edge.</param>
/// <param name="Distance">Pixels at 100 % scaling.</param>
public readonly record struct ScreenEdge(bool Far, int Distance)
{
    /// <summary>How close to an edge the strip jumps to it, and the gap that stays there.</summary>
    public const int SnapDistance = 20, Margin = 8;

    /// <summary>More than any screen has, a larger number in the settings is a mistake.</summary>
    public const int MaxDistance = 100_000;

    /// <param name="start">The left or the top edge of the free part of the screen, the end is the opposite one.</param>
    public static ScreenEdge At(int position, int length, int start, int end, double scale)
    {
        int near = position - start, far = end - position - length;
        int distance = (int)Math.Round(Math.Min(near, far) / scale);
        return new(far < near, distance <= SnapDistance ? Margin : distance);
    }

    /// <summary>Returns the left or the top end of the strip, always so that it is whole on the screen.</summary>
    public int Place(int length, int start, int end, double scale)
    {
        int distance = (int)Math.Round(Distance * scale);
        return Math.Max(start, Math.Min(Far ? end - distance - length : start + distance, end - length));
    }
}

/// <summary>The place of a floating strip.</summary>
/// <param name="Screen">The name of the screen. Empty for the main one, whichever it is.</param>
public readonly record struct FloatingSpot(string Screen, ScreenEdge Horizontal, ScreenEdge Vertical)
{
    /// <summary>In the corner above the clock, close to where the strip was on the taskbar.</summary>
    public static readonly FloatingSpot Default = new("", new(Far: true, ScreenEdge.Margin), new(Far: true, ScreenEdge.Margin));
}
