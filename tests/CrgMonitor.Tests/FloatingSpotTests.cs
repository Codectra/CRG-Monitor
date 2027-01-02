public class FloatingSpotTests
{
    private const int Start = -1920, End = 0, Length = 300;

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void The_strip_stays_where_it_was_put(double scale)
    {
        int reach = (int)Math.Ceiling((ScreenEdge.SnapDistance + 1) * scale);
        for (int position = Start + reach; position <= End - Length - reach; position++)
        {
            var edge = ScreenEdge.At(position, Length, Start, End, scale);
            Assert.InRange(edge.Place(Length, Start, End, scale), position - 1, position + 1); // distances are saved for a scaling of 100 %
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Close_to_an_edge_it_snaps_to_the_same_small_distance(double scale)
    {
        int margin = (int)Math.Round(ScreenEdge.Margin * scale);
        for (int away = -50; away <= ScreenEdge.SnapDistance * scale; away++)
        {
            Assert.Equal(Start + margin, ScreenEdge.At(Start + away, Length, Start, End, scale).Place(Length, Start, End, scale));
            Assert.Equal(End - Length - margin, ScreenEdge.At(End - Length - away, Length, Start, End, scale).Place(Length, Start, End, scale));
        }
    }

    [Fact]
    public void A_longer_strip_grows_away_from_the_closer_edge()
    {
        var left = ScreenEdge.At(Start + 100, Length, Start, End, 1);
        Assert.Equal(Start + 100, left.Place(Length + 80, Start, End, 1));
        var right = ScreenEdge.At(End - Length - 100, Length, Start, End, 1);
        Assert.Equal(End - 100, right.Place(Length + 80, Start, End, 1) + Length + 80);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void On_a_smaller_screen_the_whole_strip_stays_visible(bool far)
    {
        var edge = new ScreenEdge(far, 900);
        Assert.InRange(edge.Place(Length, 0, 1000, 1), 0, 1000 - Length);
        Assert.Equal(0, edge.Place(1200, 0, 1000, 1)); // longer than the screen: at least its beginning
    }

    [Fact]
    public void It_starts_in_the_corner_above_the_clock_of_the_main_screen()
    {
        var spot = FloatingSpot.Default;
        Assert.Equal("", spot.Screen);
        Assert.Equal((1920 - 300 - 8, 1032 - 48 - 8), (spot.Horizontal.Place(300, 0, 1920, 1), spot.Vertical.Place(48, 0, 1032, 1)));
    }
}
