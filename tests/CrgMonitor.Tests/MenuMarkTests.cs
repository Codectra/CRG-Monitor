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
    public void There_are_six_separate_dots(double scale)
    {
        int width = MenuMark.Width(scale);
        var pixels = Draw(true, false, scale);
        var open = pixels.Index().Where(p => p.Item >> 24 > 100).Select(p => p.Index).ToHashSet();
        int dots = 0;
        while (open.Count > 0)
        {
            dots++;
            var stack = new Stack<int>([open.First()]);
            while (stack.TryPop(out int p))
                if (open.Remove(p))
                    foreach (int next in new[] { p - 1, p + 1, p - width, p + width }) stack.Push(next);
        }
        Assert.Equal(6, dots);
    }
}
