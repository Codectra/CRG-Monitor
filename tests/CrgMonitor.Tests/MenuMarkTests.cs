using CrgMonitor.Core;

namespace CrgMonitor.Tests;

public class MenuMarkTests
{
    private const uint GripColor = 0x808080, CheckColor = 0x102030;

    private static uint[] Draw(bool grip, bool check, double scale)
    {
        var pixels = new uint[MenuMark.Width(scale) * MenuMark.Height(scale)];
        MenuMark.Draw(grip, check, scale, GripColor, CheckColor, pixels);
        return pixels;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    [InlineData(3)]
    public void The_dots_are_left_and_the_check_mark_is_right_of_the_grip_area(double scale)
    {
        int width = MenuMark.Width(scale), grip = MenuMark.GripWidth(scale);
        var dots = Draw(true, false, scale);
        var tick = Draw(false, true, scale);
        Assert.Contains(dots, p => p >> 24 > 200);
        Assert.Contains(tick, p => p >> 24 > 150);
        Assert.All(dots.Index(), p => Assert.True(p.Item == 0 || p.Index % width < grip));
        Assert.All(tick.Index(), p => Assert.True(p.Item == 0 || p.Index % width >= grip));
        Assert.Equal(dots.Zip(tick, (a, b) => a | b), Draw(true, true, scale));
        Assert.All(Draw(false, false, scale), p => Assert.Equal(0u, p));
    }

    [Fact]
    public void Colors_are_multiplied_by_the_opacity()
    {
        foreach (uint pixel in Draw(true, true, 1.5))
        {
            uint alpha = pixel >> 24;
            Assert.All([pixel >> 16 & 0xFF, pixel >> 8 & 0xFF, pixel & 0xFF], channel => Assert.True(channel <= alpha));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void There_are_six_separate_dots(double scale) => Assert.Equal(6, Shapes(Draw(true, false, scale), MenuMark.Width(scale)));

    private static uint[] DrawLogo(double scale)
    {
        var pixels = new uint[MenuMark.Width(scale) * MenuMark.Height(scale)];
        MenuMark.DrawLogo(scale, pixels);
        return pixels;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    [InlineData(3)]
    public void The_logo_stands_where_the_check_marks_are(double scale)
    {
        int width = MenuMark.Width(scale), grip = MenuMark.GripWidth(scale);
        var logo = DrawLogo(scale);
        Assert.All(logo.Index(), p => Assert.True(p.Item == 0 || p.Index % width >= grip));
        Assert.All(logo.Index(), p => Assert.True(p.Item == 0 || p.Index % width < width - 1 && p.Index >= width && p.Index < logo.Length - width, "The logo touches the edge."));
        Assert.All(logo, pixel => Assert.True((pixel >> 16 & 0xFF) <= pixel >> 24 && (pixel >> 8 & 0xFF) <= pixel >> 24 && (pixel & 0xFF) <= pixel >> 24));
    }

    /// <summary>The colors of the brand for light backgrounds: the hexagon in ink, the inner C in turquoise.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void The_logo_has_the_colors_of_the_brand(double scale)
    {
        var solid = DrawLogo(scale).Where(pixel => pixel >> 24 == 0xFF).Select(pixel => pixel & 0xFFFFFF).ToHashSet();
        Assert.Contains(MenuMark.LogoInk, solid);
        Assert.Contains(MenuMark.LogoAccent, solid);
    }

    /// <summary>Even without scaling the C inside does not melt into the hexagon around it.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void The_hexagon_and_the_c_inside_stay_apart(double scale) => Assert.Equal(2, Shapes(DrawLogo(scale), MenuMark.Width(scale)));

    /// <summary>Counts the separate areas of clearly visible pixels.</summary>
    private static int Shapes(uint[] pixels, int width)
    {
        var open = pixels.Index().Where(p => p.Item >> 24 > 100).Select(p => p.Index).ToHashSet();
        int shapes = 0;
        while (open.Count > 0)
        {
            shapes++;
            var stack = new Stack<int>([open.First()]);
            while (stack.TryPop(out int p))
                if (open.Remove(p))
                    foreach (int next in new[] { p - 1, p + 1, p - width, p + width }) stack.Push(next);
        }
        return shapes;
    }
}
