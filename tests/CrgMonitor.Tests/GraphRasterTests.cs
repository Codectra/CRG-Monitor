public class GraphRasterTests
{
    private const int Width = 60, Height = 30;

    private static byte[] Draw(GraphStyle style, double scale, params double?[] values)
    {
        var history = new History(240);
        foreach (var value in values) history.Add(value);
        var pixels = new byte[Width * Height];
        Array.Fill(pixels, (byte)99); // leftovers of the previous drawing must disappear
        GraphRaster.Draw(style, history, Width, Height, scale, pixels);
        return pixels;
    }

    private static double?[] Constant(double value) => Enumerable.Repeat((double?)value, 240).ToArray();

    private static int Solid(byte[] pixels) => pixels.Count(p => p >= 200);

    /// <summary>Rows of a column that are clearly drawn, 0 is the top one.</summary>
    private static int[] Rows(byte[] pixels, int column) => Enumerable.Range(0, Height).Where(y => pixels[y * Width + column] >= 120).ToArray();

    public static TheoryData<GraphStyle, double> All()
    {
        var data = new TheoryData<GraphStyle, double>();
        foreach (var style in Enum.GetValues<GraphStyle>())
            foreach (double scale in new[] { 0.5, 1, 1.25, 1.5, 2, 3 })
                data.Add(style, scale);
        return data;
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Higher_load_never_draws_less(GraphStyle style, double scale)
    {
        int Highest(double load) => Enumerable.Range(0, Width).Select(x => Rows(Draw(style, scale, Constant(load)), x)).Where(r => r.Length > 0).Select(r => r[0]).DefaultIfEmpty(Height).Min();
        int previous = Height;
        foreach (double load in new[] { 0.0, 10, 25, 50, 75, 100 })
        {
            int top = Highest(load);
            Assert.True(top <= previous, $"{load} %");
            previous = top;
        }
        Assert.InRange(previous, 0, 2);
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Survives_missing_values_and_tiny_sizes(GraphStyle style, double scale)
    {
        Draw(style, scale);
        Draw(style, scale, 50);
        Draw(style, scale, null, 50, null, null, 80, 90, null);
        Draw(style, scale, -20, 500, double.NaN);
        var history = new History(240);
        for (int i = 0; i < 300; i++) history.Add(i % 100);
        foreach (var (width, height) in new[] { (1, 1), (3, 2), (2, 40), (200, 1) })
            GraphRaster.Draw(style, history, width, height, scale, new byte[width * height]);
    }

    [Theory]
    [MemberData(nameof(All))]
    public void The_newest_value_is_on_the_right(GraphStyle style, double scale)
    {
        var values = Constant(0);
        values[^1] = values[^2] = 100;
        var pixels = Draw(style, scale, values);
        int Weight(int from, int to) => Enumerable.Range(from, to - from).Sum(x => Rows(pixels, x).Count(y => y < Height / 2));
        Assert.True(Weight(Width / 2, Width) > 0);
        Assert.Equal(0, Weight(0, Width / 2));
    }

    [Fact]
    public void A_line_leaves_the_space_below_empty_and_an_area_fills_it()
    {
        Assert.Equal(0, Draw(GraphStyle.Line, 1.5, Constant(80))[(Height - 1) * Width + 30]);
        Assert.InRange(Draw(GraphStyle.AreaLine, 1.5, Constant(80))[(Height - 1) * Width + 30], 40, 120);
        Assert.True(Draw(GraphStyle.Area, 1.5, Constant(80))[(Height - 1) * Width + 30] >= 200);
    }

    [Fact]
    public void Area_height_matches_the_load()
    {
        Assert.Equal(Width * Height / 2, Solid(Draw(GraphStyle.Area, 1, Constant(50))));
        Assert.Equal(Width * Height, Solid(Draw(GraphStyle.Area, 1, Constant(100))));
    }

    [Fact]
    public void Bars_have_gaps_between_them()
    {
        var pixels = Draw(GraphStyle.Bars, 1.5, Constant(100));
        int empty = Enumerable.Range(0, Width).Count(x => Rows(pixels, x).Length == 0);
        Assert.InRange(empty, 5, Width / 2);
    }

    [Fact]
    public void Blocks_show_the_whole_grid_dimly()
    {
        var pixels = Draw(GraphStyle.Blocks, 1.5);
        Assert.Equal(0, Solid(pixels));
        Assert.Contains(pixels, p => p is > 20 and < 60);
        Assert.True(Solid(Draw(GraphStyle.Blocks, 1.5, Constant(1))) > 0);
        Assert.Equal(0, Solid(Draw(GraphStyle.Blocks, 1.5, Constant(0))));
    }
}
