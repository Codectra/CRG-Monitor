public class AppSettingsTests
{
    [Theory]
    [InlineData("")]
    [InlineData("\0garbage=\nrefresh=abc\nitem=\n====\nitem=cpu;yes;sideways\nitem=disk:\nitem=board:12;on;both;60;0;x\nitem=fan:1")]
    public void Unreadable_text_gives_defaults(string text)
    {
        var s = AppSettings.Parse(text);
        Assert.Equal([new("cpu"), new("gpu"), new("ram")], s.Entries);
        Assert.True(s.ShowTemperatures);
        Assert.True(s.CheckForUpdates);
        Assert.Equal(1000, s.RefreshMs);
        Assert.False(s.FirstRunDone);
    }

    [Fact]
    public void Every_value_survives_a_round_trip()
    {
        var s = new AppSettings
        {
            ShowTemperatures = false,
            RefreshMs = 500,
            FirstRunDone = true,
            CheckForUpdates = false,
            AdminTemperatures = true,
        };
        s.Update(new("cpu", false, DisplayMode.Number));
        s.Update(new("gpu", true, DisplayMode.Graph));
        s.Add("board:1", "H₂O; a=b");
        s.Update(s.Find("board:1")! with { Mode = DisplayMode.Graph, Limit = 55, Visible = false });
        s.Move("ram", -1);
        var r = AppSettings.Parse(s.Serialize());
        Assert.Equal(["cpu", "ram", "gpu", "board:1"], r.Entries.Select(e => e.Id));
        Assert.Equal(s.Entries, r.Entries);
        Assert.Equal("H₂O; a=b", r.Find("board:1")!.Name);
        Assert.False(r.ShowTemperatures);
        Assert.Equal(500, r.RefreshMs);
        Assert.True(r.FirstRunDone);
        Assert.False(r.CheckForUpdates);
        Assert.True(r.AdminTemperatures);
        Assert.False(AppSettings.Parse("").AdminTemperatures); // asking for administrator rights is never a default
    }

    /// <summary>Older versions skip a line they do not know, so their line with the item stays as it was.</summary>
    [Fact]
    public void An_item_keeps_a_look_of_its_own()
    {
        var s = new AppSettings();
        s.Add("disk:A B=C", "SSD");
        Assert.DoesNotContain("itemlook", s.Serialize());
        string before = s.Serialize();
        s.Update(s.Find("gpu")! with { Width = StripWidth.Wide });
        s.Update(s.Find("disk:A B=C")! with { Style = StripStyle.Columns, Graph = GraphStyle.Blocks, Width = StripWidth.Narrow });
        Assert.Equal(before.Split('\n'), s.Serialize().Split('\n').Where(line => !line.StartsWith("itemlook=")));
        Assert.Contains("itemlook=gpu;;;wide\n", s.Serialize());
        Assert.Contains("itemlook=disk:A B=C;columns;blocks;narrow\n", s.Serialize());
        foreach (var style in Enum.GetValues<StripStyle>())
            foreach (var graph in Enum.GetValues<GraphStyle>())
                foreach (var width in Enum.GetValues<StripWidth>())
                {
                    s.Update(s.Find("cpu")! with { Style = style, Graph = graph, Width = width });
                    Assert.Equal(s.Entries.Where(entry => entry.Id != "disk:A B=C"), AppSettings.Parse(s.Serialize()).Entries.Where(entry => entry.Metric is not null));
                }
    }

    [Theory]
    [InlineData("itemlook=cpu;big;bars;wide", StripStyle.Big, GraphStyle.Bars, StripWidth.Wide)]
    [InlineData("itemlook=cpu;huge;;narrow", null, null, StripWidth.Narrow)]
    [InlineData("itemlook=cpu;2;1;0", null, null, null)]
    [InlineData("itemlook=cpu;big", StripStyle.Big, null, null)]
    [InlineData("itemlook=board:1;big;bars;wide", null, null, null)]
    [InlineData("itemlook=", null, null, null)]
    public void Only_known_looks_of_known_items_are_read(string line, StripStyle? style, GraphStyle? graph, StripWidth? width)
    {
        var s = AppSettings.Parse("item=cpu;on;both\n" + line);
        Assert.Equal(new("cpu") { Style = style, Graph = graph, Width = width }, s.Find("cpu"));
        Assert.Equal(["cpu", "gpu", "ram"], Ids(s));
        Assert.Equal((StripStyle.Line, GraphStyle.AreaLine, StripWidth.Normal), (s.Style, s.Graph, s.Width));
    }

    [Theory]
    [InlineData("0.5", 500)]
    [InlineData("1", 1000)]
    [InlineData("2", 2000)]
    [InlineData("5", 5000)]
    [InlineData("10", 10_000)]
    [InlineData("7", 1000)]
    [InlineData("0", 1000)]
    [InlineData("0.1", 1000)]
    [InlineData("500", 1000)]
    [InlineData("-5", 1000)]
    public void Only_offered_refresh_rates_are_accepted(string stored, int used) =>
        Assert.Equal(used, AppSettings.Parse($"refresh={stored}").RefreshMs);

    /// <summary>In seconds, so that versions which knew only whole ones can still read them.</summary>
    [Theory]
    [InlineData(500, "0.5")]
    [InlineData(1000, "1")]
    [InlineData(10_000, "10")]
    public void The_refresh_rate_is_stored_in_seconds(int ms, string stored) =>
        Assert.Contains($"\nrefresh={stored}\n", new AppSettings { RefreshMs = ms }.Serialize());

    private static string[] Ids(AppSettings s) => s.Entries.Select(e => e.Id).ToArray();

    [Fact]
    public void Items_can_be_moved_and_stop_at_the_ends()
    {
        var s = new AppSettings();
        Assert.Equal(["cpu", "gpu", "ram"], Ids(s));
        Assert.False(s.CanMove("cpu", -1));
        Assert.False(s.CanMove("ram", 1));
        s.Move("cpu", -1);
        Assert.Equal(["cpu", "gpu", "ram"], Ids(s));
        s.Move("ram", -1);
        s.Move("ram", -1);
        Assert.Equal(["ram", "cpu", "gpu"], Ids(s));
    }

    [Fact]
    public void Moving_skips_hidden_items()
    {
        var s = new AppSettings();
        s.Update(new("gpu", Visible: false));
        s.Add(SensorId.Gpu, "VGA");
        s.Update(s.Find(SensorId.Gpu)! with { Visible = false });
        Assert.False(s.CanMove("ram", 1)); // only a hidden item is further right
        s.Move("cpu", 1);
        Assert.Equal(["ram", "gpu", "cpu", SensorId.Gpu], Ids(s));
    }

    [Fact]
    public void An_added_temperature_gets_its_name_limit_and_a_free_color()
    {
        var s = new AppSettings();
        s.Add("board:1", "  H₂O ");
        Assert.Equal(new("board:1", true, DisplayMode.Both, 70, 3, "H₂O"), s.Entries[^1]);
        Assert.Equal("H₂O:", s.Entries[^1].Label);
        s.Add("disk:Samsung SSD", "");
        Assert.Equal(new("disk:Samsung SSD", true, DisplayMode.Both, 80, 0, "SSD"), s.Entries[^1]);
    }

    [Fact]
    public void Only_known_sensors_can_be_added_and_each_of_them_once()
    {
        var s = new AppSettings();
        foreach (var id in new[] { "", "x", "cpu", "board:0", "board:12", "board:01", "ram:9", "disk:", "board:1" }) s.Add(id, "A");
        s.Add("board:1", "B");
        Assert.Equal(["cpu", "gpu", "ram", "board:1"], Ids(s));
        Assert.Equal("A", s.Entries[^1].Name);
    }

    [Fact]
    public void There_is_a_limit_on_added_temperatures()
    {
        var s = new AppSettings();
        for (int i = 1; i <= BoardSensors.Count; i++) s.Add(SensorId.Board(i), "");
        Assert.False(s.CanAdd);
        Assert.Equal(3 + AppSettings.MaxAdded, s.Entries.Count);
        string tooMany = string.Concat(Enumerable.Range(1, 11).Select(i => $"item=board:{i};on;both;60;0;x\n"));
        Assert.Equal(3 + AppSettings.MaxAdded, AppSettings.Parse(tooMany).Entries.Count);
    }

    [Fact]
    public void Added_temperatures_can_be_removed_but_built_in_metrics_cannot()
    {
        var s = new AppSettings();
        s.Add("board:1", "A");
        s.Remove("board:1");
        s.Remove("cpu");
        Assert.Equal(["cpu", "gpu", "ram"], Ids(s));
    }

    [Fact]
    public void Renaming_to_nothing_gives_the_default_name()
    {
        var s = new AppSettings();
        s.Add("board:4", "A");
        s.Update(s.Find("board:4")! with { Name = " " });
        Assert.Equal("MB 4", s.Find("board:4")!.Name);
    }

    [Theory]
    [InlineData("Voda", "Voda")]
    [InlineData(" a\tb\r\n", "ab")]
    [InlineData("123456789012345", "123456789012")]
    [InlineData("12345678901 x", "12345678901")]
    [InlineData("12345678901😀", "12345678901")]
    public void Names_are_short_and_in_one_line(string entered, string used) => Assert.Equal(used, StripEntry.CleanName(entered));

    [Fact]
    public void Missing_and_repeated_items_do_not_break_the_strip()
    {
        var s = AppSettings.Parse("item=ram;off;graph\nitem=ram;on;both\nitem=board:2;on;both;61;9;");
        Assert.Equal([new("ram", false, DisplayMode.Graph), new("board:2", true, DisplayMode.Both, 70, 0, "MB 2"), new("cpu"), new("gpu")], s.Entries);
    }

    [Fact]
    public void Style_survives_a_round_trip_and_an_unknown_one_gives_the_default()
    {
        foreach (var style in Enum.GetValues<StripStyle>())
            Assert.Equal(style, AppSettings.Parse(new AppSettings { Style = style }.Serialize()).Style);
        Assert.Equal(StripStyle.Line, new AppSettings().Style);
        Assert.Equal(StripStyle.Line, AppSettings.Parse("style=sideways").Style);
        Assert.Equal(StripStyle.Line, AppSettings.Parse("style=3").Style);
    }

    [Fact]
    public void Looks_survive_a_round_trip_and_unknown_ones_give_the_default()
    {
        foreach (var theme in Enum.GetValues<ColorTheme>())
            Assert.Equal(theme, AppSettings.Parse(new AppSettings { Theme = theme }.Serialize()).Theme);
        foreach (var graph in Enum.GetValues<GraphStyle>())
            Assert.Equal(graph, AppSettings.Parse(new AppSettings { Graph = graph }.Serialize()).Graph);
        foreach (var width in Enum.GetValues<StripWidth>())
            Assert.Equal(width, AppSettings.Parse(new AppSettings { Width = width }.Serialize()).Width);

        foreach (var s in new[] { new AppSettings(), AppSettings.Parse("colors=7\ngraph=pie\nwidth=0") })
        {
            Assert.Equal(StripWidth.Normal, s.Width);
            Assert.Equal(ColorTheme.Aurora, s.Theme);
            Assert.Equal(GraphStyle.AreaLine, s.Graph);
        }
    }

    [Fact]
    public void The_place_survives_a_round_trip()
    {
        foreach (var placement in Enum.GetValues<StripPlacement>())
            Assert.Equal(placement, AppSettings.Parse(new AppSettings { Placement = placement }.Serialize()).Placement);
        foreach (var spot in new FloatingSpot[] { FloatingSpot.Default, new("", new(false, 8), new(true, 250)), new(@"\\?\DISPLAY#ABC1234#5&1a2b3c4d&0&UID256#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}", new(true, 0), new(false, 1200)), new("a;b=c", new(true, 1), new(true, 2)) })
            Assert.Equal(spot, AppSettings.Parse(new AppSettings { Spot = spot }.Serialize()).Spot);
    }

    [Theory]
    [InlineData("")]
    [InlineData("place=3\nposition=")]
    [InlineData("place=floating\nposition=right;8")]
    [InlineData("position=up;8;bottom;8;")]
    [InlineData("position=right;8;left;8;")]
    [InlineData("position=right;-8;bottom;8;")]
    [InlineData("position=right;8;bottom;99999999999;")]
    public void Without_a_readable_place_the_strip_is_on_the_taskbar_and_would_float_above_the_clock(string text)
    {
        var s = AppSettings.Parse(text);
        Assert.Equal(StripPlacement.TaskbarEnd, s.Placement);
        Assert.Equal(FloatingSpot.Default, s.Spot);
    }

    private static readonly SensorReading[] WithDisks = [new("temp:cpu", 50), new("board:1", 30), new("disk:Windows", 40), new("disk:Games", 35)];

    [Fact]
    public void The_first_start_adds_the_first_disk_and_a_removed_one_stays_away()
    {
        var s = new AppSettings();
        Assert.True(s.OfferDisk(WithDisks));
        Assert.Equal(["cpu", "gpu", "ram", "disk:Windows"], s.Entries.Select(entry => entry.Id));
        Assert.Equal(("SSD", 80), (s.Entries[3].Title, s.Entries[3].Limit));
        Assert.False(s.OfferDisk(WithDisks));
        s.Remove("disk:Windows");
        s = AppSettings.Parse(s.Serialize());
        Assert.False(s.OfferDisk(WithDisks));
        Assert.Equal(3, s.Entries.Count);
    }

    [Fact]
    public void No_disk_is_added_next_to_one_that_the_user_has_chosen_or_later()
    {
        var s = AppSettings.Parse("item=disk:Games;on;both;80;3;Hry");
        Assert.True(s.OfferDisk(WithDisks));
        Assert.Equal(["disk:Games", "cpu", "gpu", "ram"], s.Entries.Select(entry => entry.Id));
        s = new();
        Assert.True(s.OfferDisk([new("temp:cpu", 50)]));
        Assert.False(s.OfferDisk(WithDisks));
        Assert.Equal(3, s.Entries.Count);
    }

    [Fact]
    public void Language_survives_a_round_trip_and_is_english_by_default()
    {
        foreach (var language in Enum.GetValues<Language>())
            Assert.Equal(language, AppSettings.Parse(new AppSettings { Language = language }.Serialize()).Language);
        Assert.Equal(Language.English, new AppSettings().Language);
        Assert.Equal(Language.English, AppSettings.Parse("language=xx").Language);
        Assert.Equal(Language.Slovak, AppSettings.Parse("language=sk").Language);
    }


    [Theory]
    [InlineData(0, 3, "gpu,ram,board:1,cpu")]
    [InlineData(3, 0, "board:1,cpu,gpu,ram")]
    [InlineData(1, 2, "cpu,ram,gpu,board:1")]
    [InlineData(2, 2, "cpu,gpu,ram,board:1")]
    [InlineData(-1, 2, "cpu,gpu,ram,board:1")]
    [InlineData(1, 4, "cpu,gpu,ram,board:1")]
    [InlineData(4, 0, "cpu,gpu,ram,board:1")]
    public void Dragging_puts_an_item_anywhere_and_the_others_make_room(int from, int to, string order)
    {
        var s = new AppSettings();
        s.Add("board:1", "H₂O");
        s.MoveTo(from, to);
        Assert.Equal(order, string.Join(",", s.Entries.Select(entry => entry.Id)));
        Assert.Equal(order, string.Join(",", AppSettings.Parse(s.Serialize()).Entries.Select(entry => entry.Id)));
    }

    [Fact]
    public void Dragging_keeps_everything_else_about_the_item()
    {
        var s = new AppSettings();
        s.Add("board:1", "H₂O");
        s.Update(s.Find("cpu")! with { Visible = false, Mode = DisplayMode.Graph });
        var before = s.Entries.OrderBy(entry => entry.Id).ToArray();
        s.MoveTo(0, 3);
        Assert.Equal(before, s.Entries.OrderBy(entry => entry.Id));
    }

    [Theory]
    [InlineData("sk", Language.Slovak)]
    [InlineData("pt", Language.Portuguese)]
    [InlineData("xx", Language.English)]
    [InlineData("", Language.English)]
    public void The_installer_can_pass_its_language(string code, Language language) =>
        Assert.Equal(language, AppSettings.Parse(string.Join('\n', (string[])["--installed", "language=" + code])).Language);
}
