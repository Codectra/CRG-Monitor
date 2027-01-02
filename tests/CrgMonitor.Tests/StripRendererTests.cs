using CrgMonitor;

public unsafe class StripRendererTests
{
    private static readonly Snapshot Values = new(37, 82, 45, [new("temp:cpu", 61), new("temp:gpu", 92), new("temp:ram", 44), new("disk:A", 50)]);

    /// <summary>The menu leaves this place free, so no look may be larger.</summary>
    [Theory]
    [InlineData(StripPlacement.Horizontal, 96)]
    [InlineData(StripPlacement.Vertical, 144)]
    public void The_largest_look_is_as_large_as_it_says(StripPlacement placement, uint dpi)
    {
        using var renderer = new StripRenderer();
        var settings = new AppSettings { Placement = placement, Style = StripStyle.Columns };
        string before = settings.Serialize();
        Size Draw() => renderer.Draw(settings, Values, _ => new(10), 1040, 1920, dpi, lightTheme: false);
        Draw(); // now it knows that the RAM has a temperature
        var largest = renderer.Largest(settings, 1040, 1920, dpi);
        Assert.Equal(before, settings.Serialize());
        var sizes = new List<Size>();
        foreach (var style in Enum.GetValues<StripStyle>())
            foreach (var width in Enum.GetValues<StripWidth>())
            {
                (settings.Style, settings.Width) = (style, width);
                sizes.Add(Draw());
            }
        Assert.Equal(largest, new(sizes.Max(size => size.Width), sizes.Max(size => size.Height)));
        Assert.True(sizes.Distinct().Count() > 3);
    }

    /// <summary>While the menu is open, every item can get any look, also one that no other item has.</summary>
    [Theory]
    [InlineData(StripPlacement.Horizontal)]
    [InlineData(StripPlacement.Vertical)]
    public void No_mix_of_looks_is_larger_than_the_largest_one(StripPlacement placement)
    {
        using var renderer = new StripRenderer();
        var settings = new AppSettings { Placement = placement };
        settings.Add("disk:A", "WWWWWWWWWWWW");
        settings.Update(settings.Find("cpu")! with { Mode = DisplayMode.Number, Style = StripStyle.Columns, Width = StripWidth.Narrow });
        string before = settings.Serialize();
        Size Draw() => renderer.Draw(settings, Values, _ => new(10), 1040, 1920, 96, lightTheme: false);
        Draw();
        var largest = renderer.Largest(settings, 1040, 1920, 96);
        Assert.Equal(before, settings.Serialize());
        var widths = new HashSet<int>();
        var looks = Enum.GetValues<StripStyle>().SelectMany(style => Enum.GetValues<StripWidth>().Select(width => (style, width))).ToArray();
        foreach (var common in looks)
            foreach (var own in looks)
                foreach (string id in (string[])["cpu", "disk:A"])
                    foreach (var mode in Enum.GetValues<DisplayMode>())
                    {
                        (settings.Style, settings.Width) = common;
                        foreach (var entry in settings.Entries.ToArray()) settings.Update(entry with { Mode = DisplayMode.Both, Style = null, Width = null });
                        settings.Update(settings.Find(id)! with { Mode = mode, Style = own.style, Width = own.width });
                        var size = Draw();
                        Assert.True(size.Width <= largest.Width && size.Height <= largest.Height, $"{common} {id} {own} {mode}: {size} is larger than {largest}");
                        widths.Add(size.Width);
                    }
        Assert.InRange(largest.Width, widths.Max(), widths.Max() * 1.1);
    }

    [Fact]
    public void An_item_can_have_another_type_of_graph()
    {
        using var renderer = new StripRenderer();
        uint[] Look(GraphStyle common, GraphStyle? own)
        {
            var settings = Settings(StripStyle.Line, common);
            settings.Update(settings.Find("disk:A")! with { Graph = own });
            return Pixels(renderer, Draw(renderer, settings, Values));
        }
        var (area, blocks, mixed) = (Look(GraphStyle.AreaLine, null), Look(GraphStyle.Blocks, null), Look(GraphStyle.AreaLine, GraphStyle.Blocks));
        int width = area.Length / 72, different = Enumerable.Range(0, area.Length).Where(i => mixed[i] != area[i]).Min(i => i % width);
        Assert.InRange(different, width * 7 / 10, width - 20); // only the last of the four items
        Assert.All(Enumerable.Range(0, area.Length), i => Assert.Equal(i % width < different ? area[i] : blocks[i], mixed[i]));
    }

    private static readonly Snapshot Nothing = new(null, null, null, []);

    private static AppSettings Settings(StripStyle style, GraphStyle graph = GraphStyle.AreaLine)
    {
        var settings = new AppSettings { Style = style, Graph = graph };
        settings.Add("disk:A", "SSD");
        return settings;
    }

    private static History Wave(StripEntry entry)
    {
        var history = new History(240);
        for (int i = 0; i < 240; i++) history.Add(50 + 50 * Math.Sin(i / 10.0));
        return history;
    }

    private static Size Draw(StripRenderer renderer, AppSettings settings, Snapshot snapshot, int height = 72, uint dpi = 144, bool light = false) =>
        renderer.Draw(settings, snapshot, Wave, height, 7680, dpi, light);

    /// <summary>The pixels as Windows gets them.</summary>
    private static uint[] Pixels(StripRenderer renderer, Size size)
    {
        var pixels = new uint[size.Width * size.Height];
        var info = new BitmapInfoHeader { Size = 40, Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32 };
        nint screen = Native.CreateCompatibleDC(0), bitmap = Native.CreateDIBSection(0, info, 0, out uint* bits, 0, 0);
        nint original = Native.SelectObject(screen, bitmap);
        Assert.True(Gdi.BitBlt(screen, 0, 0, size.Width, size.Height, renderer.Dc, 0, 0, 0xCC0020));
        Native.GdiFlush();
        new Span<uint>(bits, pixels.Length).CopyTo(pixels);
        Native.SelectObject(screen, original);
        Native.DeleteObject(bitmap);
        Native.DeleteDC(screen);
        return pixels;
    }

    public static TheoryData<StripStyle, int, uint, bool> EveryLook()
    {
        var all = new TheoryData<StripStyle, int, uint, bool>();
        foreach (var style in Enum.GetValues<StripStyle>())
            foreach (var (height, dpi) in ((int, uint)[])[(48, 96), (60, 120), (72, 144), (96, 192), (32, 96), (20, 144)])
                foreach (bool light in (bool[])[false, true]) all.Add(style, height, dpi, light);
        return all;
    }

    [Theory]
    [MemberData(nameof(EveryLook))]
    public void Every_look_draws_something_visible_with_correct_transparency(StripStyle style, int height, uint dpi, bool light)
    {
        using var renderer = new StripRenderer();
        var size = Draw(renderer, Settings(style), Values, height, dpi, light);
        Assert.Equal(height, size.Height);
        Assert.InRange(size.Width, 20, 7680 * 4 / 10);
        var pixels = Pixels(renderer, size);
        Assert.True(pixels.Count(pixel => pixel >> 24 > 200) > 50, "There is no text.");
        // Windows needs every channel multiplied by the opacity, and at least some opacity to send the clicks to the strip.
        Assert.All(pixels, pixel =>
        {
            uint alpha = pixel >> 24;
            Assert.True(alpha > 0 && (pixel >> 16 & 0xFF) <= alpha && (pixel >> 8 & 0xFF) <= alpha && (pixel & 0xFF) <= alpha, $"{pixel:X8}");
        });
    }

    /// <summary>Between two items there is empty space, a thin line as high as the graphs and empty space again.</summary>
    [Theory]
    [InlineData(48, 96, false)]
    [InlineData(72, 144, true)]
    public void Thin_lines_separate_the_items_of_the_vertical_style(int height, uint dpi, bool light)
    {
        using var renderer = new StripRenderer();
        foreach (var style in Enum.GetValues<StripStyle>())
        {
            var size = Draw(renderer, Settings(style), Values, height, dpi, light);
            var pixels = Pixels(renderer, size);
            uint[] Column(int x) => Enumerable.Range(0, size.Height).Select(y => pixels[y * size.Width + x]).Where(pixel => pixel != 0x01000000).ToArray();
            int lines = 0, width = (int)Math.Round(dpi / 96.0);
            for (int x = 1; x < size.Width - width; x++)
            {
                if (Column(x - 1).Length > 0 || Column(x + width).Length > 0) continue;
                var line = Enumerable.Range(x, width).SelectMany(Column).ToArray();
                if (line.Length == width * (int)Math.Round(29 * dpi / 96.0) && line.Distinct().Count() == 1) lines++;
            }
            Assert.Equal(style == StripStyle.Vertical ? 3 : 0, lines);
        }
    }

    private static readonly StripPlacement[] OnTaskbar = [StripPlacement.TaskbarStart, StripPlacement.TaskbarCenter, StripPlacement.TaskbarEnd];

    [Theory]
    [InlineData(48, 96)]
    [InlineData(40, 96)]
    [InlineData(60, 120)]
    [InlineData(72, 144)]
    [InlineData(96, 192)]
    [InlineData(28, 96)]
    public void A_strip_on_a_taskbar_at_a_side_is_exactly_as_wide_as_the_taskbar(int width, uint dpi)
    {
        foreach (var placement in OnTaskbar)
            foreach (var style in Enum.GetValues<StripStyle>())
            {
                using var renderer = new StripRenderer();
                var settings = Settings(style);
                settings.Placement = placement;
                settings.Add("board:1", "A very long name");
                var size = renderer.Draw(settings, Values, Wave, 1080, width, dpi, lightTheme: false);
                Assert.Equal(width, size.Width);
                Assert.InRange(size.Height, 5 * 30 * width / 48, 5 * 60 * width / 40);
                Assert.Equal(size.Height, renderer.Least(settings, 1080, width, dpi));
                var pixels = Pixels(renderer, size);
                Assert.True(pixels.Count(pixel => pixel >> 24 > 200) > 50, "There is no text.");
                Assert.All(pixels, pixel => Assert.True(pixel >> 24 > 0));
                // No number is cut off.
                for (int y = 0; y < size.Height; y++) Assert.True(pixels[y * width] >> 24 <= 1 && pixels[y * width + width - 1] >> 24 <= 1);
            }
    }

    [Theory]
    [InlineData(StripStyle.Line)]
    [InlineData(StripStyle.Big)]
    [InlineData(StripStyle.Overlay)]
    [InlineData(StripStyle.Vertical)]
    public void A_strip_fits_into_the_free_part_of_the_taskbar_down_to_the_numbers(StripStyle style)
    {
        using var renderer = new StripRenderer();
        var settings = Settings(style);
        settings.Width = StripWidth.Wide;
        int Width(int free) => renderer.Draw(settings, Values, Wave, 72, 7680, 144, lightTheme: false, free: free).Width;
        int full = Width(int.MaxValue), least = renderer.Least(settings, 72, 7680, 144);
        Assert.Equal(full, Width(full));
        Assert.InRange(least, 100, full - 100);
        for (int free = full - 1; free >= least; free -= 7) Assert.InRange(Width(free), least, free);
        Assert.Equal(least, Width(10));
        Assert.Equal(full, Width(int.MaxValue));
    }

    /// <summary>The dot must not move anything or cover a number.</summary>
    [Theory]
    [MemberData(nameof(EveryLook))]
    public void A_new_version_adds_a_dot_into_the_empty_corner(StripStyle style, int height, uint dpi, bool light)
    {
        using var renderer = new StripRenderer();
        var size = Draw(renderer, Settings(style), Values, height, dpi, light);
        var usual = Pixels(renderer, size);
        Assert.Equal(size, renderer.Draw(Settings(style), Values, Wave, height, 7680, dpi, light, news: true));
        var marked = Pixels(renderer, size);
        var changed = Enumerable.Range(0, usual.Length).Where(i => usual[i] != marked[i]).ToArray();
        Assert.InRange(changed.Length, 4, height * height / 10);
        Assert.All(changed, i => Assert.Equal(0x01000000u, usual[i])); // it was empty
        Assert.All(changed, i => Assert.True(i % size.Width > size.Width * 3 / 4 && i / size.Width < height / 2));
        Assert.Contains(changed, i => marked[i] == (0xFF000000 | StripColors.News(light)));
        Assert.All(marked, pixel => Assert.True((pixel >> 16 & 0xFF) <= pixel >> 24 && (pixel >> 8 & 0xFF) <= pixel >> 24 && (pixel & 0xFF) <= pixel >> 24));
    }

    public static TheoryData<StripPlacement, StripStyle, uint, bool> EveryFloatingLook()
    {
        var all = new TheoryData<StripPlacement, StripStyle, uint, bool>();
        foreach (var placement in (StripPlacement[])[StripPlacement.Horizontal, StripPlacement.Vertical])
            foreach (var style in Enum.GetValues<StripStyle>())
                foreach (uint dpi in (uint[])[96, 120, 144, 192])
                    foreach (bool light in (bool[])[false, true]) all.Add(placement, style, dpi, light);
        return all;
    }

    [Theory]
    [MemberData(nameof(EveryFloatingLook))]
    public void A_floating_strip_is_drawn_on_a_panel_with_round_corners(StripPlacement placement, StripStyle style, uint dpi, bool light)
    {
        using var renderer = new StripRenderer();
        var settings = Settings(style);
        settings.Placement = placement;
        var size = Draw(renderer, settings, Values, height: 1032, dpi, light);
        Assert.Equal(placement == StripPlacement.Vertical, size.Height > size.Width);
        var pixels = Pixels(renderer, size);
        var (color, opacity) = StripColors.Panel(light);
        uint shade = (color & 0xFF) * opacity / 255, panel = opacity << 24 | shade << 16 | shade << 8 | shade;
        Assert.True(pixels.Count(pixel => pixel == panel) > pixels.Length / 4, "The panel is not under the strip.");
        int right = size.Width - 1, bottom = size.Height - 1;
        Assert.All([(0, 0), (right, 0), (0, bottom), (right, bottom)], corner => Assert.Equal(0u, pixels[corner.Item2 * size.Width + corner.Item1]));
        for (int y = 0; y < size.Height; y++)
            for (int x = 0; x < size.Width; x++)
            {
                uint pixel = pixels[y * size.Width + x], alpha = pixel >> 24;
                Assert.True((pixel >> 16 & 0xFF) <= alpha && (pixel >> 8 & 0xFF) <= alpha && (pixel & 0xFF) <= alpha, $"{pixel:X8}");
                int radius = (int)(8 * dpi / 96);
                bool corner = Math.Min(x, right - x) < radius && Math.Min(y, bottom - y) < radius;
                Assert.True(corner || alpha >= opacity, $"{x}, {y} is {pixel:X8}"); // also for the mouse
                Assert.True(pixels[y * size.Width + right - x] >> 24 == alpha || !corner, "The corners are not the same.");
            }
    }

    [Theory]
    [MemberData(nameof(EveryFloatingLook))]
    public void A_new_version_adds_its_dot_also_to_a_floating_strip(StripPlacement placement, StripStyle style, uint dpi, bool light)
    {
        using var renderer = new StripRenderer();
        var settings = Settings(style);
        settings.Placement = placement;
        var size = Draw(renderer, settings, Values, height: 1032, dpi, light);
        var usual = Pixels(renderer, size);
        Assert.Equal(size, renderer.Draw(settings, Values, Wave, 1032, 7680, dpi, light, news: true));
        var marked = Pixels(renderer, size);
        var changed = Enumerable.Range(0, usual.Length).Where(i => usual[i] != marked[i]).ToArray();
        Assert.Contains(changed, i => marked[i] == (0xFF000000 | StripColors.News(light)));
        var (color, opacity) = StripColors.Panel(light);
        uint shade = (color & 0xFF) * opacity / 255;
        Assert.All(changed, i => Assert.Equal(opacity << 24 | shade << 16 | shade << 8 | shade, usual[i])); // only the panel was there
    }

    [Theory]
    [InlineData(300)]
    [InlineData(500)]
    public void A_vertical_strip_with_many_items_shrinks_to_the_height_of_the_screen(int height)
    {
        var settings = new AppSettings { Placement = StripPlacement.Vertical, Style = StripStyle.Overlay };
        for (int i = 1; i <= AppSettings.MaxAdded; i++) settings.Add(SensorId.Board(i), "");
        using var renderer = new StripRenderer();
        Assert.True(Draw(renderer, settings, Values, height: 5000).Height > 700);
        Assert.InRange(Draw(renderer, settings, Values, height).Height, height * 0.85, height);
    }

    [Theory]
    [InlineData(900)]
    [InlineData(600)]
    public void A_horizontal_strip_with_many_items_shrinks_to_the_width_of_the_screen(int width)
    {
        var settings = new AppSettings { Placement = StripPlacement.Horizontal };
        for (int i = 1; i <= AppSettings.MaxAdded; i++) settings.Add(SensorId.Board(i), "Long name");
        using var renderer = new StripRenderer();
        Assert.InRange(renderer.Draw(settings, Values, Wave, 2000, width, 144, lightTheme: false).Width, width * 0.7, width);
    }

    [Fact]
    public void A_floating_strip_with_everything_hidden_is_a_dot_on_a_panel()
    {
        foreach (var placement in (StripPlacement[])[StripPlacement.Horizontal, StripPlacement.Vertical])
        {
            var settings = new AppSettings { Placement = placement };
            foreach (var entry in settings.Entries.ToArray()) settings.Update(entry with { Visible = false });
            using var renderer = new StripRenderer();
            var size = Draw(renderer, settings, Values);
            Assert.InRange(size.Width, 16, 48);
            Assert.InRange(size.Height, 16, 48);
            Assert.True(Pixels(renderer, size).Distinct().Count() > 2);
        }
    }

    [Theory]
    [InlineData(GraphStyle.Area)]
    [InlineData(GraphStyle.Line)]
    [InlineData(GraphStyle.Bars)]
    [InlineData(GraphStyle.Blocks)]
    public void Graph_types_look_different(GraphStyle graph)
    {
        using var renderer = new StripRenderer();
        var usual = Pixels(renderer, Draw(renderer, Settings(StripStyle.Line), Values));
        var other = Pixels(renderer, Draw(renderer, Settings(StripStyle.Line, graph), Values));
        Assert.NotEqual(usual, other);
    }

    [Fact]
    public void The_same_values_give_the_same_picture_and_the_same_place()
    {
        using var renderer = new StripRenderer();
        var settings = Settings(StripStyle.Line);
        var size = Draw(renderer, settings, Values);
        var first = Pixels(renderer, size);
        // The strip must not jump when values appear and disappear.
        Assert.Equal(size, Draw(renderer, settings, Nothing));
        Assert.NotEqual(first, Pixels(renderer, size));
        Assert.Equal(size, Draw(renderer, settings, Values));
        Assert.Equal(first, Pixels(renderer, size));
    }

    [Fact]
    public void With_everything_hidden_there_is_still_a_dot_to_click_on()
    {
        var settings = new AppSettings();
        foreach (var entry in settings.Entries.ToArray()) settings.Update(entry with { Visible = false });
        using var renderer = new StripRenderer();
        var size = Draw(renderer, settings, Values);
        Assert.True(size.Width > 0);
        Assert.Contains(Pixels(renderer, size), pixel => pixel >> 24 > 100);
    }

    [Fact]
    public void Added_temperatures_are_drawn_by_their_own_limit()
    {
        var entry = new StripEntry("disk:A", Limit: 80, Name: "SSD");
        Assert.Equal(LoadMath.TemperaturePercent(50, 80), StripRenderer.GraphPercent(entry, Values));
        Assert.Null(StripRenderer.GraphPercent(entry, Nothing));
        Assert.Equal([37, 82, 45], new AppSettings().Entries.Select(metric => StripRenderer.GraphPercent(metric, Values)));
    }

    [Fact]
    public void Drawing_for_a_long_time_leaves_nothing_behind()
    {
        using var renderer = new StripRenderer();
        void DrawAll()
        {
            foreach (var style in Enum.GetValues<StripStyle>())
                foreach (uint dpi in (uint[])[96, 144]) Draw(renderer, Settings(style), Values, (int)dpi / 2, dpi);
        }
        DrawAll();
        var before = Resources.Count();
        for (int i = 0; i < 50; i++) DrawAll();
        Assert.InRange(Resources.Count().Gdi, 0, before.Gdi + 15);
        renderer.Dispose();
        Assert.True(Resources.Count().Gdi < before.Gdi);
    }
}

internal static partial class Gdi
{
    [System.Runtime.InteropServices.LibraryImport("gdi32")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    public static partial bool BitBlt(nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);
}
