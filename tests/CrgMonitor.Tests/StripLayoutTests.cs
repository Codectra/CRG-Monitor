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

    private static void NothingOverlaps(StripPlan plan, int height, int items = 4)
    {
        Assert.Equal(items, plan.Items.Length);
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
        foreach (var item in Build(With(StripStyle.Line), ramTemperature: true).Items.Concat(Build(With(StripStyle.Line, width: StripWidth.Wide), ramTemperature: true).Items))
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
    }

    private static TextBox Of(StripItem item, TextRole role) => item.Texts.Single(t => t.Role == role);

    private static (int, int) RowOf(StripItem item, TextRole role) => (Of(item, role).Y, Of(item, role).Height);

    /// <summary>Whatever an item shows, its name, its numbers and its graph are where the other items have them.</summary>
    [Theory]
    [MemberData(nameof(Styles))]
    public void Every_item_has_everything_at_the_same_place(StripStyle style)
    {
        foreach (var width in Widths)
            foreach (bool ramTemperature in (bool[])[true, false])
                foreach (string name in (string[])["X", "SSD"])
                    foreach (double scale in (double[])[1, 1.25, 1.5])
                    {
                        var items = Build(With(style, name: name, width: width), scale, (int)(48 * scale), ramTemperature: ramTemperature).Items;
                        (int, int, int) Place(StripItem item, TextRole role) => (Of(item, role).X - item.X, Of(item, role).Y, Of(item, role).Height);
                        string which = $"{width}, {name}, {scale}, RAM {ramTemperature}";
                        void Same<T>(IEnumerable<T> places, string what) => Assert.True(places.Distinct().Count() == 1, $"{what} ({which}): {string.Join(" ", places)}");
                        Same(items.Select(item => item.Width), "widths");
                        Same(items.Select(item => Place(item, TextRole.Label)), "names");
                        Same(items.Select(item => item.Graph is { } g ? g with { X = g.X - item.X } : default), "graphs");
                        Same(items.Take(3).Select(item => Place(item, TextRole.Percent)), "loads");
                        // In some looks the only number of an added item is as large as the loads, so it is where they are.
                        bool large = style is StripStyle.Big or StripStyle.Overlay;
                        Same(items.Take(3).Where(item => Has(item, TextRole.Temperature)).Select(item => Place(item, TextRole.Temperature))
                            .Concat(large ? [] : [Place(items[3], TextRole.Temperature)]), "temperatures");
                        if (large) Same([Place(items[0], TextRole.Percent), Place(items[3], TextRole.Temperature)], "large numbers");
                    }
    }

    [Fact]
    public void Names_next_to_large_numbers_are_in_the_middle_when_nothing_is_below_them()
    {
        foreach (var item in Build(With(StripStyle.Big, temperatures: false)).Items)
            Assert.Equal(RowOf(item, item.Entry.Id == Added ? TextRole.Temperature : TextRole.Percent), RowOf(item, TextRole.Label));
    }

    /// <summary>The load is always above the temperature, also in an item that has only one of them.</summary>
    [Theory]
    [InlineData(StripStyle.Line)]
    [InlineData(StripStyle.Vertical)]
    [InlineData(StripStyle.Columns)]
    public void A_single_number_is_in_the_row_where_the_other_items_have_it(StripStyle style)
    {
        foreach (var width in style == StripStyle.Line ? [StripWidth.Narrow] : Widths)
            foreach (var mode in (DisplayMode[])[DisplayMode.Both, DisplayMode.Number])
            {
                var items = Build(With(style, mode, width: width)).Items; // RAM has no temperature here and the last item has no load
                Assert.Single(items.Take(3).Select(item => RowOf(item, TextRole.Percent)).Distinct());
                Assert.Single(items.Where(item => Has(item, TextRole.Temperature)).Select(item => RowOf(item, TextRole.Temperature)).Distinct());
                Assert.True(RowOf(items[0], TextRole.Percent).Item1 < RowOf(items[3], TextRole.Temperature).Item1);
                Assert.Single(items.Select(item => RowOf(item, TextRole.Label)).Distinct());
            }
    }

    [Theory]
    [InlineData(StripStyle.Line)]
    [InlineData(StripStyle.Vertical)]
    [InlineData(StripStyle.Columns)]
    public void When_no_item_has_two_numbers_all_of_them_are_in_one_row(StripStyle style)
    {
        var items = Build(With(style, temperatures: false, width: StripWidth.Narrow)).Items;
        Assert.Single(items.Select(item => RowOf(item, item.Entry.Id == Added ? TextRole.Temperature : TextRole.Percent)).Distinct());
        if (style == StripStyle.Line) Assert.All(items, item => Assert.Equal(item.Width, item.Graph!.Value.Width));
    }

    [Theory]
    [InlineData(StripStyle.Line, StripWidth.Narrow)]
    [InlineData(StripStyle.Vertical, StripWidth.Narrow)]
    [InlineData(StripStyle.Vertical, StripWidth.Normal)]
    [InlineData(StripStyle.Vertical, StripWidth.Wide)]
    public void Graphs_are_equally_wide_whatever_an_item_shows(StripStyle style, StripWidth width)
    {
        foreach (string name in (string[])["X", "H₂O", "WWWWWWWWWWWW"])
        {
            var settings = With(style, name: name, width: width);
            settings.Add("disk:A", "SSD");
            settings.Update(settings.Find("disk:A")! with { Mode = DisplayMode.Graph });
            foreach (var plan in (StripPlan[])[Build(settings), Build(settings, ramTemperature: true)])
                Assert.Single(plan.Items.Select(item => item.Graph!.Value.Width).Distinct());
        }
    }

    [Fact]
    public void In_the_vertical_style_the_numbers_are_behind_the_graph()
    {
        foreach (var placement in (StripPlacement[])[StripPlacement.TaskbarEnd, StripPlacement.Vertical])
            foreach (var width in Widths)
            {
                var settings = With(StripStyle.Vertical, width: width);
                settings.Placement = placement;
                foreach (var item in Build(settings, height: placement == StripPlacement.Vertical ? 1000 : 48).Items)
                {
                    var graph = item.Graph!.Value;
                    Assert.True(Of(item, TextRole.Label).X + Of(item, TextRole.Label).Width < graph.X);
                    Assert.All(item.Texts.Where(t => t.Role != TextRole.Label), t => Assert.True(graph.X + graph.Width < t.X));
                }
            }
    }

    /// <summary>The numbers of one item are as close to the name of the next one as to their own graph.</summary>
    [Theory]
    [MemberData(nameof(Styles))]
    public void Only_items_of_the_vertical_style_next_to_each_other_have_lines_between_them(StripStyle style)
    {
        foreach (double scale in (double[])[0.8, 1, 1.5, 2])
            foreach (var width in Widths)
            {
                var plan = Build(With(style, width: width), scale, (int)(48 * scale));
                Assert.Equal(style == StripStyle.Vertical ? 3 : 0, plan.Lines.Length);
                foreach (var (index, line) in plan.Lines.Index())
                {
                    int before = plan.Items[index].X + plan.Items[index].Width, after = plan.Items[index + 1].X;
                    Assert.True(line.Width >= 1 && line.X - before >= 2 && after - line.X - line.Width >= 2, $"{before} {line} {after}");
                    Assert.InRange(line.X - before - (after - line.X - line.Width), -1, 1); // in the middle
                    Assert.Equal((plan.Items[0].Graph!.Value.Y, plan.Items[0].Graph!.Value.Height), (line.Y, line.Height));
                }
                Assert.Empty(Stack(With(style, width: width), scale).Lines);
            }
        Assert.Empty(Build(Hide(With(style), "gpu", "ram", Added)).Lines);
    }

    /// <summary>Items below each other have no common rows, so an empty one would only make a hole.</summary>
    [Fact]
    public void In_a_stack_of_numbers_a_single_one_is_right_below_its_name()
    {
        var items = Stack(With(StripStyle.Columns)).Items;
        int Distance(StripItem item, TextRole role) => Of(item, role).Y - Of(item, TextRole.Label).Y;
        Assert.Equal(Distance(items[0], TextRole.Percent), Distance(items[2], TextRole.Percent));
        Assert.Equal(Distance(items[0], TextRole.Percent), Distance(items[3], TextRole.Temperature));
        Assert.Equal(Of(items[0], TextRole.Percent).Height, Of(items[3], TextRole.Temperature).Height);
        Assert.Single(items.Zip(items.Skip(1), (item, next) => Rows(next).Top - Rows(item).Bottom).Distinct());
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

    private static StripPlan Stack(AppSettings settings, double scale = 1, bool ramTemperature = false, int height = 1000)
    {
        settings.Placement = StripPlacement.Vertical;
        return Build(settings, scale, height, ramTemperature: ramTemperature);
    }

    [Theory]
    [MemberData(nameof(EveryCombination))]
    public void A_floating_strip_looks_like_the_one_on_the_taskbar_and_is_as_high_as_it_needs(StripStyle style, DisplayMode mode, bool temperatures, bool ramTemperature, double scale, int height)
    {
        foreach (var width in Widths)
        {
            var settings = With(style, mode, temperatures, width: width);
            settings.Update(settings.Entries[1] with { Mode = DisplayMode.Number }); // lower than the others
            var strip = Build(settings, scale, height, ramTemperature: ramTemperature);
            settings.Placement = StripPlacement.Horizontal;
            var plan = Build(settings, scale, height, ramTemperature: ramTemperature);
            NothingOverlaps(plan, plan.Height);
            Assert.Equal(strip.Width, plan.Width);
            Assert.Equal(strip.Items.Select(item => (item.X, item.Width)), plan.Items.Select(item => (item.X, item.Width)));
            // The space around is the same, only the text over a graph keeps its distance from a graph that is not shown.
            int padding = (int)Math.Round(8 * scale), more = style == StripStyle.Overlay ? padding : 0;
            Assert.InRange(plan.Items.Min(item => Rows(item).Top), padding, padding + more);
            Assert.InRange(plan.Items.Max(item => Rows(item).Bottom), plan.Height - padding - more, plan.Height - padding);
            var moved = plan.Items.Zip(strip.Items, (floating, item) => Rows(floating).Top - Rows(item).Top);
            Assert.True(moved.Max() - moved.Min() <= 1, $"The items moved by {string.Join(", ", moved)}");
        }
    }

    /// <summary>A taskbar at a side is about as wide as the usual one is high.</summary>
    [Theory]
    [MemberData(nameof(EveryCombination))]
    public void On_a_taskbar_at_a_side_only_numbers_are_below_each_other(StripStyle style, DisplayMode mode, bool temperatures, bool ramTemperature, double scale, int side)
    {
        foreach (var placement in (StripPlacement[])[StripPlacement.TaskbarStart, StripPlacement.TaskbarCenter, StripPlacement.TaskbarEnd])
            foreach (var width in Widths)
            {
                var settings = With(style, mode, temperatures, name: "WWWWWWWWWWWW", width: width);
                settings.Placement = placement;
                var plan = StripLayout.Build(settings, ramTemperature, scale, 2000, Unlimited, Measure, side);
                Assert.Equal(4, plan.Items.Length);
                Assert.Equal(side, plan.Width);
                int previousBottom = 0;
                foreach (var item in plan.Items)
                {
                    Assert.Null(item.Graph);
                    Assert.True(Has(item, item.Entry.Metric is null ? TextRole.Temperature : TextRole.Percent));
                    Assert.Equal(temperatures && (item.Entry.Metric != MetricKind.Ram || ramTemperature) || item.Entry.Metric is null, Has(item, TextRole.Temperature));
                    var (top, bottom) = Rows(item);
                    Assert.True(top > previousBottom);
                    previousBottom = bottom;
                    // In the middle of the taskbar, and nothing reaches its edges.
                    Assert.InRange(item.X, 2, side / 4);
                    Assert.InRange(item.X + item.Width + item.X - side, -1, 1);
                    Assert.All(item.Texts, t => Assert.True(t.X >= item.X && t.X + t.Width <= item.X + item.Width, $"{t}"));
                    for (int i = 0; i < item.Texts.Length; i++)
                        for (int j = i + 1; j < item.Texts.Length; j++)
                            Assert.False(Overlap(item.Texts[i], item.Texts[j]), $"{item.Texts[i]} and {item.Texts[j]}");
                }
                Assert.True(plan.Height > previousBottom);
                Assert.EndsWith("…", plan.Items[3].Label);
                Assert.Equal(["CPU:", "GPU:", "RAM:"], plan.Items.Take(3).Select(item => item.Label));
            }
    }

    private static (int Top, int Bottom) Rows(StripItem item)
    {
        var all = item.Texts.Select(t => (Top: t.Y, Bottom: t.Y + t.Height)).ToList();
        if (item.Graph is { } g) all.Add((g.Y, g.Y + g.Height));
        return (all.Min(r => r.Top), all.Max(r => r.Bottom));
    }

    [Theory]
    [MemberData(nameof(EveryCombination))]
    public void In_a_stack_nothing_leaves_its_place_or_overlaps(StripStyle style, DisplayMode mode, bool temperatures, bool ramTemperature, double scale, int height)
    {
        foreach (var width in Widths)
        {
            var settings = With(style, mode, temperatures, name: "WWWWWWWWWWWW", width: width);
            settings.Update(settings.Entries[1] with { Mode = DisplayMode.Number }); // not all of them have a graph
            var plan = Stack(settings, scale, ramTemperature, height);
            Assert.Equal(4, plan.Items.Length);
            int padding = (int)Math.Round(8 * scale), previousBottom = 0;
            foreach (var item in plan.Items)
            {
                var (top, bottom) = Rows(item);
                int more = style == StripStyle.Overlay && item.Graph is null ? padding : 0;
                Assert.InRange(top, previousBottom + padding, previousBottom + 2 * padding + more);
                previousBottom = bottom;
                Assert.Equal(padding, item.X);
                Assert.Equal(plan.Width - 2 * padding, item.Width);
                Assert.All(item.Texts, t => Assert.True(t.X >= item.X && t.X + t.Width <= item.X + item.Width, $"{t}"));
                for (int i = 0; i < item.Texts.Length; i++)
                    for (int j = i + 1; j < item.Texts.Length; j++)
                        Assert.False(Overlap(item.Texts[i], item.Texts[j]), $"{item.Texts[i]} and {item.Texts[j]}");
                if (item.Graph is not { } g) continue;
                Assert.True(g.X >= item.X && g.X + g.Width <= item.X + item.Width && g.Width > 0 && g.Height > 0, $"{g}");
                if (g.Kind != GraphKind.Backdrop)
                    Assert.All(item.Texts, t => Assert.False(Overlap(t, new(t.Role, 0, g.X, g.Y, g.Width, g.Height, default)), $"{t} and {g}"));
            }
            Assert.InRange(plan.Height, previousBottom + padding, previousBottom + padding + (style == StripStyle.Overlay ? padding : 0));
        }
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void In_a_stack_graphs_and_numbers_are_in_columns(StripStyle style)
    {
        foreach (var width in Widths)
        {
            // RAM has no temperature here and the last item has no load.
            var items = Stack(With(style, name: "WWWWWWWWWWWW", width: width)).Items;

            Assert.Single(items.Take(3).Select(item => (Of(item, TextRole.Percent).X, Of(item, TextRole.Percent).Width)).Distinct());
            Assert.Single(items.Take(2).Select(item => (Of(item, TextRole.Temperature).X, Of(item, TextRole.Temperature).Width)).Distinct());
            Assert.Single(items.Select(item => Of(item, TextRole.Label).X).Distinct());
            if (style == StripStyle.Columns) continue;
            Assert.Single(items.Select(item => item.Graph!.Value.X).Distinct());
            // In the narrow line style the temperature is next to the graph, if there is one.
            if (style == StripStyle.Line && width == StripWidth.Narrow) continue;
            Assert.Single(items.Select(item => item.Graph!.Value.Width).Distinct());
        }
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void A_stack_is_narrower_and_higher_than_the_strip_on_the_taskbar(StripStyle style)
    {
        StripPlan strip = Build(With(style)), stack = Stack(With(style));
        Assert.True(stack.Width < strip.Width && stack.Height > strip.Height);
        Assert.Equal(48, strip.Height);
        Assert.Equal(strip.Items.Select(item => item.Entry.Id), stack.Items.Select(item => item.Entry.Id));
    }

    /// <summary>The two slow values at the right end look different from the metrics.</summary>
    private static AppSettings Mixed(StripStyle style, StripWidth width, StripStyle? ownStyle, StripWidth? ownWidth, DisplayMode mode = DisplayMode.Both, bool temperatures = true)
    {
        var settings = With(style, mode, temperatures, width: width);
        settings.Add("disk:A", "SSD");
        foreach (var id in (string[])[Added, "disk:A"]) settings.Update(settings.Find(id)! with { Mode = mode, Style = ownStyle, Width = ownWidth });
        return settings;
    }

    private static IEnumerable<(StripStyle Style, StripWidth Width)> EveryLook() => Enum.GetValues<StripStyle>().SelectMany(style => Widths.Select(width => (style, width)));

    /// <summary>Everything in an item, measured from its left edge.</summary>
    private static string Inside(StripItem item) =>
        $"{item.Label} {item.Width} {string.Join(" ", item.Texts.Select(t => t with { X = t.X - item.X }))} {(item.Graph is { } g ? g with { X = g.X - item.X } : null)}";

    [Theory]
    [MemberData(nameof(EveryCombination))]
    public void Looks_can_be_mixed(StripStyle style, DisplayMode mode, bool temperatures, bool ramTemperature, double scale, int height)
    {
        foreach (var width in Widths)
            foreach (var own in EveryLook())
            {
                var settings = Mixed(style, width, own.Style, own.Width, mode, temperatures);
                var plan = Build(settings, scale, height, ramTemperature: ramTemperature);
                NothingOverlaps(plan, height, items: 5);
                Assert.Equal((own.Style != StripStyle.Columns && mode != DisplayMode.Number, style != StripStyle.Columns && mode != DisplayMode.Number), (plan.Items[4].Graph is not null, plan.Items[0].Graph is not null));
                var stack = Stack(settings, scale, ramTemperature, height);
                Assert.Single(stack.Items.Select(item => (item.X, item.Width)).Distinct());
                int previousBottom = 0;
                foreach (var item in stack.Items)
                {
                    var (top, bottom) = Rows(item);
                    Assert.True(top > previousBottom);
                    previousBottom = bottom;
                    Assert.All(item.Texts, t => Assert.True(t.X >= item.X && t.X + t.Width <= item.X + item.Width, $"{t}"));
                }
                Assert.True(previousBottom < stack.Height);
            }
    }

    [Fact]
    public void A_look_of_its_own_changes_only_its_item()
    {
        foreach (var (style, width) in EveryLook().Where(look => look.Style != StripStyle.Columns))
            foreach (var own in EveryLook())
                foreach (bool ramTemperature in (bool[])[true, false])
                {
                    var alone = Build(Hide(Mixed(style, width, null, null), Added, "disk:A"), ramTemperature: ramTemperature).Items;
                    var mixed = Build(Mixed(style, width, own.Style, own.Width), ramTemperature: ramTemperature).Items;
                    Assert.Equal(alone.Select(item => (item.X, Inside(item))), mixed.Take(3).Select(item => (item.X, Inside(item))));
                }
    }

    [Fact]
    public void A_look_of_its_own_is_the_same_as_that_look_of_the_whole_strip()
    {
        foreach (var (style, width) in EveryLook())
            foreach (var own in EveryLook().Where(look => look.Style != StripStyle.Columns && look.Style != style))
            {
                var whole = Build(Hide(Mixed(own.Style, own.Width, null, null), "cpu", "gpu", "ram")).Items;
                Assert.Equal(whole.Select(Inside), Build(Mixed(style, width, own.Style, own.Width)).Items.Skip(3).Select(Inside));
            }
        foreach (var (style, width) in EveryLook()) // also when it is the one that the strip has already
            Assert.Equal(Build(Mixed(style, width, null, null)).Items.Select(Inside), Build(Mixed(style, width, style, width)).Items.Select(Inside));
    }

    /// <summary>One item with another width still has the same rows as the others.</summary>
    [Fact]
    public void Another_width_moves_no_row()
    {
        foreach (var (style, width) in EveryLook())
            foreach (var own in Widths.Where(own => style != StripStyle.Line || (own == StripWidth.Narrow) == (width == StripWidth.Narrow)))
            {
                var items = Build(Mixed(style, width, null, own)).Items;
                Assert.Equal(Build(Mixed(style, width, null, null)).Items.Select(item => string.Join(" ", item.Texts.Select(t => (t.Role, t.Y, t.Height)))), items.Select(item => string.Join(" ", item.Texts.Select(t => (t.Role, t.Y, t.Height)))));
                Assert.Equal(items[3].Width, items[4].Width);
            }
    }

    [Fact]
    public void Names_above_numbers_are_in_the_row_of_the_other_names()
    {
        foreach (double scale in (double[])[0.8, 1, 1.25, 1.5, 2])
        {
            var settings = Mixed(StripStyle.Line, StripWidth.Normal, StripStyle.Columns, null);
            var items = Build(settings, scale, (int)(48 * scale)).Items;
            Assert.Single(items.Select(item => (RowOf(item, TextRole.Label), Of(item, TextRole.Label).FontSize)).Distinct());
            var (number, graph) = (Of(items[4], TextRole.Temperature), items[0].Graph!.Value);
            Assert.Equal((graph.Y, graph.Height), (number.Y, number.Height));

            // Two numbers below each other need more room than a graph, but they end where it does.
            settings.Update(settings.Find("gpu")! with { Style = StripStyle.Columns });
            items = Build(settings, scale, (int)(48 * scale)).Items;
            Assert.Single(items.Select(item => (RowOf(item, TextRole.Label), Of(item, TextRole.Label).FontSize)).Distinct());
            var (load, temperature) = (Of(items[1], TextRole.Percent), Of(items[1], TextRole.Temperature));
            Assert.True(load.Height >= Math.Floor(11 * scale) && temperature.Height == load.Height, $"{load}");
            Assert.Equal(graph.Y + graph.Height, temperature.Y + temperature.Height);
        }
    }

    /// <summary>In the middle of a wide stack they would be at a place of their own.</summary>
    [Fact]
    public void In_a_stack_of_more_looks_a_name_and_its_numbers_are_in_the_columns_of_the_others()
    {
        foreach (var width in Widths)
        {
            var settings = Mixed(StripStyle.Line, width, StripStyle.Columns, null);
            settings.Update(settings.Find("gpu")! with { Style = StripStyle.Columns });
            var items = Stack(settings).Items;
            Assert.Single(items.Select(item => Of(item, TextRole.Label).X).Distinct());
            foreach (var role in (TextRole[])[TextRole.Percent, TextRole.Temperature])
                Assert.Single(items.Where(item => Has(item, role)).Select(item => Of(item, role).X + Of(item, role).Width).Distinct());
            Assert.Equal(RowOf(items[4], TextRole.Label), RowOf(items[4], TextRole.Temperature));
            Assert.Equal(Stack(Mixed(StripStyle.Line, width, null, null)).Width, Stack(settings).Width); // not wider than without them
        }
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void Short_names_of_added_items_make_no_difference_in_width(StripStyle style)
    {
        foreach (var own in Widths)
            foreach (var items in (StripItem[][])[Build(Mixed(StripStyle.Line, StripWidth.Normal, style, own)).Items[3..], Build(Hide(Mixed(style, own, null, null), "cpu", "gpu", "ram")).Items])
            {
                Assert.Equal(2, items.Length);
                Assert.Equal(items[0].Width, items[1].Width);
            }
    }

    [Fact]
    public void Between_two_looks_is_the_larger_space()
    {
        int[] Spaces(AppSettings settings)
        {
            var items = Build(settings).Items;
            return [.. items.Zip(items.Skip(1), (item, next) => next.X - item.X - item.Width)];
        }
        int normal = Spaces(With(StripStyle.Line))[0], numbers = Spaces(With(StripStyle.Columns, width: StripWidth.Narrow))[0];
        Assert.True(numbers < normal);
        Assert.Equal([normal, normal, normal, numbers], Spaces(Mixed(StripStyle.Line, StripWidth.Normal, StripStyle.Columns, StripWidth.Narrow)));
        Assert.Equal([numbers, numbers, normal, normal], Spaces(Mixed(StripStyle.Columns, StripWidth.Narrow, StripStyle.Line, StripWidth.Normal)));
    }

    /// <summary>The numbers of the vertical style are at its right end, close to whatever follows.</summary>
    [Fact]
    public void A_line_follows_every_item_of_the_vertical_style_but_the_last_one()
    {
        int[] After(AppSettings settings)
        {
            var plan = Build(settings);
            return [.. plan.Lines.Select(line => Array.FindLastIndex(plan.Items, item => item.X + item.Width <= line.X))];
        }
        Assert.Equal([0, 1, 2], After(Mixed(StripStyle.Vertical, StripWidth.Normal, StripStyle.Columns, null)));
        Assert.Equal([3], After(Mixed(StripStyle.Line, StripWidth.Normal, StripStyle.Vertical, null)));
        Assert.Empty(Stack(Mixed(StripStyle.Vertical, StripWidth.Normal, StripStyle.Columns, null)).Lines);
    }

    [Fact]
    public void Tight_space_takes_first_what_is_wide()
    {
        AppSettings Settings(StripWidth cpu, StripWidth others, StripWidth disk)
        {
            var settings = Mixed(StripStyle.Line, others, StripStyle.Big, disk);
            settings.Update(settings.Find("cpu")! with { Width = cpu });
            return settings;
        }
        var wished = Settings(StripWidth.Wide, StripWidth.Normal, StripWidth.Narrow);
        int[] widths = [.. new[] { wished, Settings(StripWidth.Normal, StripWidth.Normal, StripWidth.Narrow), Settings(StripWidth.Narrow, StripWidth.Narrow, StripWidth.Narrow) }.Select(settings => Build(settings).Width)];
        int numbers = Build(Mixed(StripStyle.Columns, StripWidth.Narrow, null, null)).Width;
        Assert.True(widths[0] > widths[1] && widths[1] > widths[2] && widths[2] > numbers, $"{string.Join(", ", widths)}, {numbers}");
        int Fit(int available) => Build(wished, available: available).Width;
        Assert.Equal([widths[0], widths[1], widths[1], widths[2], widths[2], numbers], [Fit(widths[0]), Fit(widths[0] - 1), Fit(widths[1]), Fit(widths[1] - 1), Fit(widths[2]), Fit(widths[2] - 1)]);
        Assert.Equal(numbers, Fit(0));
    }

    [Fact]
    public void On_a_taskbar_at_a_side_no_item_has_a_look_of_its_own()
    {
        string Plan(AppSettings settings)
        {
            var plan = StripLayout.Build(settings, true, 1, 2000, Unlimited, Measure, side: 48);
            return $"{plan.Height} {string.Join("\n", plan.Items.Select(item => $"{item.X} {Inside(item)}"))}";
        }
        string common = Plan(Mixed(StripStyle.Line, StripWidth.Normal, null, null));
        foreach (var own in EveryLook()) Assert.Equal(common, Plan(Mixed(StripStyle.Line, StripWidth.Normal, own.Style, own.Width)));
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
