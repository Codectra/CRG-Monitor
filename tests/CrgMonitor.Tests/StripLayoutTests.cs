public class StripLayoutTests
{
    private const int Unlimited = 100_000;
    private const string Added = "board:1";

    private static int Measure(string text, int fontSize) => (int)Math.Ceiling(text.Length * fontSize * 0.62);

    private static StripPlan Build(AppSettings settings, double scale = 1, int height = 48, int available = Unlimited, bool ramTemperature = false) =>
        StripLayout.Build(settings, ramTemperature, scale, height, available, Measure);

    private static AppSettings With(StripStyle style, DisplayMode mode = DisplayMode.Both, bool temperatures = true, string name = "H₂O", StripWidth width = StripWidth.Normal)
    {
        var settings = new AppSettings { Style = style, ShowTemperatures = temperatures, Width = width };
        settings.Add(Added, name);
        foreach (var entry in settings.Entries.ToArray()) settings.Update(entry with { Mode = mode });
        return settings;
    }

    private static AppSettings Hide(AppSettings settings, params string[] ids)
    {
        foreach (var id in ids) settings.Update(settings.Find(id)! with { Visible = false });
        return settings;
    }

    private static bool Has(StripItem item, TextRole role) => item.Texts.Any(t => t.Role == role);

    private static bool Overlap(TextBox a, TextBox b) =>
        a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

    private static readonly StripWidth[] Widths = Enum.GetValues<StripWidth>();

    public static TheoryData<StripStyle, DisplayMode, bool, bool, double, int> EveryCombination()
    {
        var data = new TheoryData<StripStyle, DisplayMode, bool, bool, double, int>();
        foreach (var style in Enum.GetValues<StripStyle>())
            foreach (var mode in Enum.GetValues<DisplayMode>())
                foreach (bool temperatures in new[] { true, false })
                foreach (bool ramTemperature in new[] { true, false })
                    foreach (var (scale, height) in new[] { (1.0, 48), (1.25, 60), (1.5, 72), (2.0, 96), (0.8, 36) })
                        data.Add(style, mode, temperatures, ramTemperature, scale, height);
        return data;
    }

    [Theory]
    [MemberData(nameof(EveryCombination))]
    public void Nothing_leaves_its_place_or_overlaps(StripStyle style, DisplayMode mode, bool temperatures, bool ramTemperature, double scale, int height)
    {
        foreach (var width in Widths) NothingOverlaps(Build(With(style, mode, temperatures, width: width), scale, height, ramTemperature: ramTemperature), height);
    }

    private static void NothingOverlaps(StripPlan plan, int height)
    {
        Assert.Equal(4, plan.Items.Length);
        int previousEnd = 0;
        foreach (var item in plan.Items)
        {
            Assert.True(item.X > previousEnd);
            previousEnd = item.X + item.Width;
            foreach (var t in item.Texts)
            {
                Assert.True(t.X >= item.X && t.X + t.Width <= previousEnd && t.Y >= 0 && t.Y + t.Height <= height, $"{t}");
                Assert.True(t.Height >= t.FontSize * 0.7 || t.Vertical, $"{t} is lower than its digits");
            }
            for (int i = 0; i < item.Texts.Length; i++)
                for (int j = i + 1; j < item.Texts.Length; j++)
                    Assert.False(Overlap(item.Texts[i], item.Texts[j]), $"{item.Texts[i]} and {item.Texts[j]}");
            if (item.Graph is not { } g) continue;
            Assert.True(g.X >= item.X && g.X + g.Width <= previousEnd && g.Y >= 0 && g.Y + g.Height <= height && g.Width > 0 && g.Height > 0, $"{g}");
            if (g.Kind != GraphKind.Backdrop)
                Assert.All(item.Texts, t => Assert.False(Overlap(t, new(t.Role, 0, g.X, g.Y, g.Width, g.Height, default)), $"{t} and {g}"));
        }
        Assert.True(previousEnd < plan.Width);
    }

    [Theory]
    [MemberData(nameof(EveryCombination))]
    public void Shows_exactly_what_was_chosen(StripStyle style, DisplayMode mode, bool temperatures, bool ramTemperature, double scale, int height)
    {
        bool numbersOnly = style == StripStyle.Columns;
        foreach (var item in Widths.SelectMany(width => Build(With(style, mode, temperatures, width: width), scale, height, ramTemperature: ramTemperature).Items))
        {
            Assert.True(Has(item, TextRole.Label));
            Assert.Equal(!numbersOnly && mode != DisplayMode.Number, item.Graph is not null);
            if (item.Entry.Id == Added)
            {
                // It has no load, so its temperature is the chosen number.
                Assert.False(Has(item, TextRole.Percent));
                Assert.Equal(numbersOnly || mode != DisplayMode.Graph, Has(item, TextRole.Temperature));
                continue;
            }
            Assert.Equal(numbersOnly || mode != DisplayMode.Graph, Has(item, TextRole.Percent));
            Assert.Equal(temperatures && (ramTemperature || item.Entry.Id != "ram"), Has(item, TextRole.Temperature));
        }
    }

    [Theory]
    [InlineData(StripStyle.Line, GraphKind.Solid)]
    [InlineData(StripStyle.Big, GraphKind.Bar)]
    [InlineData(StripStyle.Overlay, GraphKind.Backdrop)]
    [InlineData(StripStyle.Vertical, GraphKind.Solid)]
    public void Each_style_has_its_own_kind_of_graph(StripStyle style, GraphKind kind) =>
        Assert.All(Build(With(style)).Items, i => Assert.Equal(kind, i.Graph!.Value.Kind));

    [Fact]
    public void Only_the_vertical_style_turns_the_label() =>
        Assert.All(Enum.GetValues<StripStyle>(), style => Assert.All(Build(With(style)).Items,
            i => Assert.Equal(style == StripStyle.Vertical, i.Texts.Single(t => t.Role == TextRole.Label).Vertical)));

    [Fact]
    public void In_the_line_style_the_text_row_and_the_graph_are_equally_wide()
    {
        foreach (var item in Build(With(StripStyle.Line)).Items.Concat(Build(With(StripStyle.Line, width: StripWidth.Wide)).Items))
        {
            Assert.Equal(item.X, item.Graph!.Value.X);
            Assert.Equal(item.Width, item.Graph.Value.Width);
            Assert.Equal(item.X, item.Texts.Min(t => t.X));
            Assert.Equal(item.X + item.Width, item.Texts.Max(t => t.X + t.Width));
        }
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void Every_style_can_be_narrower_and_wider(StripStyle style)
    {
        var widths = Widths.Select(width => Build(With(style, width: width)).Width).ToArray();
        Assert.True(widths[0] < widths[1] && widths[1] < widths[2], string.Join(", ", widths));
    }

    [Fact]
    public void The_narrow_line_style_puts_the_temperature_next_to_the_graph()
    {
        StripPlan normal = Build(With(StripStyle.Line)), narrow = Build(With(StripStyle.Line, width: StripWidth.Narrow));
        Assert.True(narrow.Width < normal.Width * 0.8, $"{normal.Width} -> {narrow.Width}");
        var cpu = narrow.Items[0];
        TextBox percent = cpu.Texts.Single(t => t.Role == TextRole.Percent), temperature = cpu.Texts.Single(t => t.Role == TextRole.Temperature);
        Assert.Equal(cpu.X + cpu.Width, percent.X + percent.Width);
        Assert.Equal(cpu.X + cpu.Width, temperature.X + temperature.Width);
        Assert.Equal((cpu.Graph!.Value.Y, cpu.Graph.Value.Height), (temperature.Y, temperature.Height));
        Assert.True(cpu.Graph.Value.Width >= 20, $"{cpu.Graph}");
        // Without a temperature the graph gets the whole width.
        Assert.Equal(narrow.Items[2].Width, narrow.Items[2].Graph!.Value.Width);
    }

    [Theory]
    [InlineData(StripStyle.Line)]
    [InlineData(StripStyle.Big)]
    [InlineData(StripStyle.Overlay)]
    [InlineData(StripStyle.Vertical)]
    public void Tight_space_makes_the_strip_narrower_and_then_leaves_only_numbers(StripStyle style)
    {
        var widths = Widths.Select(width => Build(With(style, width: width)).Width).ToArray();
        int numbers = Build(With(StripStyle.Columns, width: StripWidth.Narrow)).Width;
        Assert.True(numbers < widths[0]);
        int Fit(int available) => Build(With(style, width: StripWidth.Wide), available: available).Width;
        Assert.Equal([widths[2], widths[1], widths[1], widths[0], widths[0], numbers],
            new[] { Fit(widths[2]), Fit(widths[2] - 1), Fit(widths[1]), Fit(widths[1] - 1), Fit(widths[0]), Fit(widths[0] - 1) });
    }

    [Fact]
    public void Follows_the_chosen_order_and_skips_hidden_items()
    {
        var s = new AppSettings();
        s.Move("ram", -1);
        Assert.Equal(["cpu", "ram", "gpu"], Build(s).Items.Select(i => i.Entry.Id));
        Assert.Equal(["ram", "gpu"], Build(Hide(s, "cpu")).Items.Select(i => i.Entry.Id));
    }

    [Fact]
    public void Nothing_visible_gives_no_items() =>
        Assert.Empty(Build(Hide(new(), "cpu", "gpu", "ram")).Items);

    [Theory]
    [MemberData(nameof(Styles))]
    public void Label_with_its_colon_fits_into_its_box(StripStyle style)
    {
        foreach (var item in Widths.SelectMany(width => Build(With(style, width: width)).Items))
        {
            var label = item.Texts.Single(t => t.Role == TextRole.Label);
            Assert.Equal(item.Entry.Label, item.Label);
            Assert.True(Measure(item.Label, label.FontSize) <= (label.Vertical ? label.Height : label.Width));
        }
    }

    public static TheoryData<StripStyle> Styles => new(Enum.GetValues<StripStyle>());

    [Theory]
    [InlineData(StripStyle.Big)]
    [InlineData(StripStyle.Overlay)]
    public void Added_temperature_is_as_large_as_the_loads(StripStyle style)
    {
        var items = Build(With(style)).Items;
        int load = items[0].Texts.Single(t => t.Role == TextRole.Percent).FontSize;
        Assert.Equal(load, items[^1].Texts.Single(t => t.Role == TextRole.Temperature).FontSize);
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void Added_temperature_does_not_change_the_built_in_metrics(StripStyle style)
    {
        var all = Build(With(style, name: "WWWWWWWWWWWW")).Items.Take(3).Select(i => (i.Entry.Id, i.X, i.Width));
        Assert.Equal(all, Build(Hide(With(style), Added)).Items.Select(i => (i.Entry.Id, i.X, i.Width)));
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void The_longest_name_fits_or_is_shortened(StripStyle style)
    {
        foreach (double scale in new[] { 0.8, 1, 1.5 })
        {
            var item = Build(With(style, name: "WWWWWWWWWWWW"), scale, 72).Items[^1];
            var box = item.Texts.Single(t => t.Role == TextRole.Label);
            Assert.True(Measure(item.Label, box.FontSize) <= (box.Vertical ? box.Height : box.Width), $"{item.Label} {box}");
            Assert.Equal(style == StripStyle.Vertical, item.Label.EndsWith('…'));
        }
    }

    [Fact]
    public void Added_temperatures_work_without_any_built_in_metric()
    {
        foreach (var style in Enum.GetValues<StripStyle>())
            Assert.Equal(Added, Assert.Single(Build(Hide(With(style, temperatures: false), "cpu", "gpu", "ram")).Items).Entry.Id);
    }
}
