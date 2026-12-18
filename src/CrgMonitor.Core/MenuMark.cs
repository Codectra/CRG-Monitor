namespace CrgMonitor.Core;

/// <summary>
/// The picture at the left edge of a menu row: dots by which the row can be dragged, then a check mark.
/// Windows can show only one picture there, so both are drawn together.
/// </summary>
public static class MenuMark
{
    // Sizes for a screen without scaling.
    private const int BaseWidth = 26, BaseHeight = 16, BaseGripWidth = 11;
    private const double DotRadius = 1.05, TickHalfWidth = 0.5;

    private static readonly double[] DotColumns = [3, 7.2], DotRows = [3.8, 8, 12.2];
    private static readonly (double X, double Y)[] Tick = [(15, 8.3), (17.7, 11), (23.4, 5.3)];

    /// <summary>The colors of the logo for light backgrounds, as 0xRRGGBB.</summary>
    public const uint LogoInk = 0x0C0E13, LogoAccent = 0x00B7CC;

    // The logo of Codectra in units of its own: a hexagon open on the right with a C inside, both drawn with round ends.
    private static readonly (double X, double Y)[] LogoOuter = [(78, 29.2), (70, 15.36), (30, 15.36), (10, 50), (30, 84.64), (70, 84.64), (78, 70.8)];
    private static readonly (double X, double Y)[] LogoInner = [(60, 32.68), (40, 32.68), (30, 50), (40, 67.32), (60, 67.32)];
    private const double LogoOuterHalfWidth = 5, LogoInnerHalfWidth = 4.25;
    // The visible logo spans 5 to 83 across and 10.36 to 89.64 down. In the menu it is 12 points tall and stands where the check mark does.
    private const double LogoScale = 12 / 79.28, LogoMiddleX = 44, LogoMiddleY = 50, LogoAtX = 18.8, LogoAtY = 8;

    public static int Width(double scale) => (int)Math.Round(BaseWidth * scale);
    public static int Height(double scale) => (int)Math.Round(BaseHeight * scale);
    public static int GripWidth(double scale) => (int)Math.Round(BaseGripWidth * scale);

    /// <summary>Fills pixels from the top row down as premultiplied 0xAARRGGBB. Colors are 0xRRGGBB.</summary>
    public static void Draw(bool grip, bool check, double scale, uint gripColor, uint checkColor, Span<uint> pixels)
    {
        int width = Width(scale), height = Height(scale);
        for (int row = 0; row < height; row++)
            for (int column = 0; column < width; column++)
            {
                double x = (column + 0.5) / scale, y = (row + 0.5) / scale;
                double dots = grip ? Coverage(DotDistance(x, y) - DotRadius, scale) : 0;
                double tick = check ? Coverage(TickDistance(x, y) - TickHalfWidth, scale) : 0;
                pixels[row * width + column] = dots > 0 ? Premultiply(gripColor, dots) : Premultiply(checkColor, tick);
            }
    }

    /// <summary>Fills pixels of the same size as <see cref="Draw"/> with the logo, premultiplied 0xAARRGGBB.</summary>
    public static void DrawLogo(double scale, Span<uint> pixels)
    {
        int width = Width(scale), height = Height(scale);
        for (int row = 0; row < height; row++)
            for (int column = 0; column < width; column++)
            {
                double x = LogoMiddleX + ((column + 0.5) / scale - LogoAtX) / LogoScale, y = LogoMiddleY + ((row + 0.5) / scale - LogoAtY) / LogoScale;
                double inner = Coverage((PathDistance(x, y, LogoInner) - LogoInnerHalfWidth) * LogoScale, scale);
                double outer = Coverage((PathDistance(x, y, LogoOuter) - LogoOuterHalfWidth) * LogoScale, scale);
                pixels[row * width + column] = inner > 0 ? Premultiply(LogoAccent, inner) : Premultiply(LogoInk, outer);
            }
    }

    private static double PathDistance(double x, double y, (double X, double Y)[] path)
    {
        double nearest = double.MaxValue;
        for (int i = 1; i < path.Length; i++) nearest = Math.Min(nearest, SegmentDistance(x, y, path[i - 1], path[i]));
        return nearest;
    }

    /// <summary>How much of a pixel is inside a shape whose edge is at the given distance from its center.</summary>
    private static double Coverage(double distance, double scale) => Math.Clamp(0.5 - distance * scale, 0, 1);

    private static double DotDistance(double x, double y)
    {
        double nearest = double.MaxValue;
        foreach (double column in DotColumns)
            foreach (double row in DotRows)
                nearest = Math.Min(nearest, double.Hypot(x - column, y - row));
        return nearest;
    }

    private static double TickDistance(double x, double y) => Math.Min(SegmentDistance(x, y, Tick[0], Tick[1]), SegmentDistance(x, y, Tick[1], Tick[2]));

    private static double SegmentDistance(double x, double y, (double X, double Y) a, (double X, double Y) b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double along = Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / (dx * dx + dy * dy), 0, 1);
        return double.Hypot(x - a.X - along * dx, y - a.Y - along * dy);
    }

    private static uint Premultiply(uint color, double share)
    {
        uint alpha = (uint)Math.Round(share * 255), result = alpha << 24;
        for (int shift = 0; shift < 24; shift += 8) result |= ((color >> shift & 0xFF) * alpha + 127) / 255 << shift;
        return result;
    }
}
