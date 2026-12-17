namespace CrgMonitor.Core;

public enum GraphStyle { AreaLine, Area, Line, Bars, Blocks }

/// <summary>Draws a graph as the opacity of each pixel, 0 to 255. The newest value is at the right edge.</summary>
public static class GraphRaster
{
    private const byte SolidOpacity = 230, AreaUnderLine = 72, UnlitBlock = 40;

    public static void Draw(GraphStyle style, History values, int width, int height, double scale, Span<byte> opacity)
    {
        opacity = opacity[..(width * height)];
        opacity.Clear();
        switch (style)
        {
            case GraphStyle.Area:
                DrawArea(values, width, height, scale, opacity, SolidOpacity, 0);
                break;
            case GraphStyle.Line:
                DrawLine(values, width, height, scale, opacity);
                break;
            case GraphStyle.Bars:
                DrawBars(values, width, height, scale, opacity);
                break;
            case GraphStyle.Blocks:
                DrawBlocks(values, width, height, scale, opacity);
                break;
            default:
                DrawArea(values, width, height, scale, opacity, AreaUnderLine, Thickness(scale));
                DrawLine(values, width, height, scale, opacity);
                break;
        }
    }

    /// <summary>Distance between two neighboring values in pixels.</summary>
    private static int Step(double scale) => Math.Max(1, (int)Math.Round(scale));

    private static double Thickness(double scale) => Math.Max(1, 1.2 * scale);

    /// <summary>A value as a share of the full height. Age 0 is the newest one.</summary>
    private static double? Share(History values, int age)
    {
        int index = values.Count - 1 - age;
        return index >= 0 && values[index] is double percent && !double.IsNaN(percent) ? Math.Clamp(percent, 0, 100) / 100 : null;
    }

    /// <summary>The center of a line of the given thickness that stays inside the graph.</summary>
    private static double LineY(double share, int height, double thickness) => thickness / 2 + (1 - share) * Math.Max(0, height - thickness);

    private static void DrawArea(History values, int width, int height, double scale, Span<byte> opacity, byte strength, double lineThickness)
    {
        int step = Step(scale);
        for (int x = 0; x < width; x++)
        {
            double age = (width - x - 0.5) / step;
            int newer = (int)age;
            if (Share(values, newer) is not double a || Share(values, newer + 1) is not double b) continue;
            double share = a + (b - a) * (age - newer);
            double top = lineThickness > 0 ? LineY(share, height, lineThickness) : Math.Min((1 - share) * height, height - 1);
            for (int y = Math.Max(0, (int)top); y < height; y++)
                opacity[y * width + x] = (byte)Math.Round(strength * Math.Clamp(y + 1 - top, 0, 1));
        }
    }

    private static void DrawLine(History values, int width, int height, double scale, Span<byte> opacity)
    {
        int step = Step(scale);
        double half = Thickness(scale) / 2;
        for (int age = 0; width - age * step > 0; age++)
        {
            if (Share(values, age) is not double newer || Share(values, age + 1) is not double older) continue;
            double x1 = width - (age + 1) * step, x2 = x1 + step;
            double y1 = LineY(older, height, 2 * half), y2 = LineY(newer, height, 2 * half);
            int left = Math.Max(0, (int)(x1 - half - 1)), right = Math.Min(width - 1, (int)(x2 + half + 1));
            int top = Math.Max(0, (int)(Math.Min(y1, y2) - half - 1)), bottom = Math.Min(height - 1, (int)(Math.Max(y1, y2) + half + 1));
            for (int y = top; y <= bottom; y++)
                for (int x = left; x <= right; x++)
                {
                    double distance = DistanceToSegment(x + 0.5, y + 0.5, x1, y1, x2, y2);
                    byte value = (byte)Math.Round(255 * Math.Clamp(half + 0.5 - distance, 0, 1));
                    ref byte pixel = ref opacity[y * width + x];
                    if (value > pixel) pixel = value;
                }
        }
    }

    private static double DistanceToSegment(double x, double y, double x1, double y1, double x2, double y2)
    {
        double dx = x2 - x1, dy = y2 - y1;
        double along = Math.Clamp(((x - x1) * dx + (y - y1) * dy) / (dx * dx + dy * dy), 0, 1);
        double ox = x - (x1 + along * dx), oy = y - (y1 + along * dy);
        return Math.Sqrt(ox * ox + oy * oy);
    }

    private static void DrawBars(History values, int width, int height, double scale, Span<byte> opacity)
    {
        var (pitch, gap) = Grid(scale);
        for (int age = 0, right = width; right > 0; age++, right -= pitch)
        {
            if (Share(values, age) is not double share) continue;
            int bar = Math.Max(1, (int)Math.Round(height * share));
            Fill(opacity, width, Math.Max(0, right - pitch + gap), height - bar, right, height, SolidOpacity);
        }
    }

    private static void DrawBlocks(History values, int width, int height, double scale, Span<byte> opacity)
    {
        var (pitch, gap) = Grid(scale);
        int rows = Math.Max(1, (height + gap) / pitch);
        for (int age = 0, right = width; right > 0; age++, right -= pitch)
        {
            double share = Share(values, age) ?? 0;
            int lit = share < 0.005 ? 0 : Math.Max(1, (int)Math.Round(share * rows));
            for (int row = 0; row < rows; row++)
            {
                // Rows are counted from the bottom and stretched to fill the height exactly.
                int bottom = height - row * (height + gap) / rows, top = height - (row + 1) * (height + gap) / rows + gap;
                Fill(opacity, width, Math.Max(0, right - pitch + gap), Math.Max(0, top), right, bottom, row < lit ? SolidOpacity : UnlitBlock);
            }
        }
    }

    /// <summary>Distance between two bars or blocks and the empty space that is part of it.</summary>
    private static (int Pitch, int Gap) Grid(double scale)
    {
        int gap = Math.Max(1, (int)Math.Round(scale));
        return (Math.Max(gap + 1, (int)Math.Round(4 * scale)), gap);
    }

    private static void Fill(Span<byte> opacity, int width, int left, int top, int right, int bottom, byte value)
    {
        for (int y = top; y < bottom; y++) opacity[(y * width + left)..(y * width + right)].Fill(value);
    }
}
