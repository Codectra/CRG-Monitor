using CrgMonitor.Core;

namespace CrgMonitor;

/// <summary>Pictures for the left edge of the menu. They must live as long as the menu that shows them.</summary>
internal sealed unsafe class MenuMarks(double scale) : IDisposable
{
    // Windows leaves this much before the picture on a screen without scaling.
    private const int LeftPadding = 7;

    /// <summary>How far from the left edge of a row the dots reach.</summary>
    public int GripReach { get; } = (int)Math.Round(LeftPadding * scale) + MenuMark.GripWidth(scale);

    /// <summary>The dots of an item that is hidden or shown on the strip.</summary>
    public nint Grip { get; } = Create(scale, grip: true, check: false);
    public nint CheckedGrip { get; } = Create(scale, grip: true, check: true);
    /// <summary>A check mark in the same place for rows that cannot be dragged.</summary>
    public nint Check { get; } = Create(scale, grip: false, check: true);
    /// <summary>The logo of Codectra in the same place, for the row that leads to the support page.</summary>
    public nint Logo { get; } = Create(scale, pixels => MenuMark.DrawLogo(scale, pixels));

    public void Dispose()
    {
        Native.DeleteObject(Grip);
        Native.DeleteObject(CheckedGrip);
        Native.DeleteObject(Check);
        Native.DeleteObject(Logo);
    }

    private static nint Create(double scale, bool grip, bool check) =>
        Create(scale, pixels => MenuMark.Draw(grip, check, scale, SystemColor(Native.COLOR_GRAYTEXT), SystemColor(Native.COLOR_MENUTEXT), pixels));

    private static nint Create(double scale, SpanAction draw)
    {
        int width = MenuMark.Width(scale), height = MenuMark.Height(scale);
        var info = new BitmapInfoHeader { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        nint bitmap = Native.CreateDIBSection(0, info, 0, out uint* pixels, 0, 0);
        if (bitmap != 0) draw(new(pixels, width * height));
        return bitmap;
    }

    private delegate void SpanAction(Span<uint> pixels);

    /// <summary>A system color as 0xRRGGBB, Windows has the channels the other way round.</summary>
    private static uint SystemColor(int index)
    {
        uint color = Native.GetSysColor(index);
        return (color & 0xFF) << 16 | color & 0xFF00 | color >> 16 & 0xFF;
    }
}
