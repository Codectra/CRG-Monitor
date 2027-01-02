public class MenuCommandTests
{
    private static readonly SensorReading[] Sensors = [new("disk:A", 40), new("board:1", 30)];

    private static AppSettings WithDisk()
    {
        var settings = new AppSettings();
        settings.Add("disk:A", "Disk");
        return settings;
    }

    private static bool Apply(AppSettings settings, int command, string? answer = null) => Apply(settings, command, out _, answer);

    private static bool Apply(AppSettings settings, int command, out string? outdated, string? answer = null) =>
        MenuCommand.Apply(settings, command, Sensors, (_, _) => answer, out outdated);

    [Fact]
    public void Every_choice_of_every_group_is_reachable()
    {
        var settings = new AppSettings();
        foreach (var (index, style) in Enum.GetValues<StripStyle>().Index())
        {
            Assert.True(Apply(settings, MenuCommand.Style + index));
            Assert.Equal(style, settings.Style);
        }
        foreach (var (index, theme) in Enum.GetValues<ColorTheme>().Index())
        {
            Assert.True(Apply(settings, MenuCommand.Theme + index));
            Assert.Equal(theme, settings.Theme);
        }
        foreach (var (index, graph) in Enum.GetValues<GraphStyle>().Index())
        {
            Assert.True(Apply(settings, MenuCommand.Graph + index));
            Assert.Equal(graph, settings.Graph);
        }
        foreach (var (index, width) in Enum.GetValues<StripWidth>().Index())
        {
            Assert.True(Apply(settings, MenuCommand.Width + index));
            Assert.Equal(width, settings.Width);
        }
        foreach (var (index, placement) in Enum.GetValues<StripPlacement>().Index())
        {
            Assert.True(Apply(settings, MenuCommand.Placement + index));
            Assert.Equal(placement, settings.Placement);
        }
        foreach (var (index, language) in Enum.GetValues<Language>().Index())
        {
            Assert.True(Apply(settings, MenuCommand.Language + index));
            Assert.Equal(language, settings.Language);
        }
        foreach (var (index, ms) in AppSettings.RefreshChoices.Index())
        {
            Assert.True(Apply(settings, MenuCommand.Refresh + index));
            Assert.Equal(ms, settings.RefreshMs);
        }
    }

    [Fact]
    public void Temperatures_are_switched_off_and_on()
    {
        var settings = new AppSettings();
        Assert.True(Apply(settings, MenuCommand.Temperatures));
        Assert.False(settings.ShowTemperatures);
        Assert.True(Apply(settings, MenuCommand.Temperatures));
        Assert.True(settings.ShowTemperatures);
    }

    /// <summary>These can be tried on the strip without choosing them, so they must not change anything else.</summary>
    [Fact]
    public void Only_looks_graphs_widths_colors_and_contents_are_the_appearance()
    {
        int[] OfItem(int index) => [
            .. Enumerable.Range(MenuCommand.Mode, Enum.GetValues<DisplayMode>().Length), .. Enumerable.Range(MenuCommand.OwnStyle, 1 + Enum.GetValues<StripStyle>().Length),
            .. Enumerable.Range(MenuCommand.OwnGraph, 1 + Enum.GetValues<GraphStyle>().Length), .. Enumerable.Range(MenuCommand.OwnWidth, 1 + Enum.GetValues<StripWidth>().Length)];
        int[] expected = [
            .. Enumerable.Range(MenuCommand.Style, Enum.GetValues<StripStyle>().Length), .. Enumerable.Range(MenuCommand.Theme, Enum.GetValues<ColorTheme>().Length),
            .. Enumerable.Range(MenuCommand.Graph, Enum.GetValues<GraphStyle>().Length), .. Enumerable.Range(MenuCommand.Width, Enum.GetValues<StripWidth>().Length),
            .. Enumerable.Range(0, 4).SelectMany(index => OfItem(index).Select(action => MenuCommand.Entry(index, action)))];
        var settings = WithDisk();
        Assert.Equal(expected, Enumerable.Range(0, MenuCommand.Entry(5, 0)).Where(MenuCommand.IsAppearance).Where(command => Apply(settings, command)));
    }

    [Fact]
    public void Numbers_that_the_menu_never_uses_change_nothing()
    {
        var settings = WithDisk();
        string before = settings.Serialize();
        var used = new HashSet<int>([MenuCommand.Temperatures, MenuCommand.AdminTemperatures, MenuCommand.CheckForUpdates]);
        used.UnionWith(Enumerable.Range(MenuCommand.Refresh, AppSettings.RefreshChoices.Length));
        used.UnionWith(Enumerable.Range(MenuCommand.Style, Enum.GetValues<StripStyle>().Length));
        used.UnionWith(Enumerable.Range(MenuCommand.Theme, Enum.GetValues<ColorTheme>().Length));
        used.UnionWith(Enumerable.Range(MenuCommand.Graph, Enum.GetValues<GraphStyle>().Length));
        used.UnionWith(Enumerable.Range(MenuCommand.Width, Enum.GetValues<StripWidth>().Length));
        used.UnionWith(Enumerable.Range(MenuCommand.Language, Enum.GetValues<Language>().Length));
        used.UnionWith(Enumerable.Range(MenuCommand.Placement, Enum.GetValues<StripPlacement>().Length));
        for (int command = 0; command < MenuCommand.Entry(0, 0); command++)
        {
            if (used.Contains(command)) continue;
            Assert.False(Apply(settings, command), $"command {command}");
            Assert.Equal(before, settings.Serialize());
        }
        Assert.False(Apply(settings, MenuCommand.Entry(settings.Entries.Count, MenuCommand.Show)));
        Assert.False(Apply(settings, MenuCommand.Entry(3, MenuCommand.Limit + StripEntry.LimitChoices.Length)));
        Assert.Equal(before, settings.Serialize());
    }

    [Fact]
    public void An_item_can_be_hidden_moved_and_shown_in_another_way()
    {
        var settings = new AppSettings();
        Assert.True(Apply(settings, MenuCommand.Entry(1, MenuCommand.Show)));
        Assert.False(settings.Entries[1].Visible);
        Assert.True(Apply(settings, MenuCommand.Entry(1, MenuCommand.Show)));
        Assert.True(Apply(settings, MenuCommand.Entry(1, MenuCommand.Left)));
        Assert.Equal(["gpu", "cpu", "ram"], settings.Entries.Select(entry => entry.Id));
        Assert.True(Apply(settings, MenuCommand.Entry(1, MenuCommand.Right)));
        Assert.Equal(["gpu", "ram", "cpu"], settings.Entries.Select(entry => entry.Id));
        foreach (var mode in Enum.GetValues<DisplayMode>())
        {
            Assert.True(Apply(settings, MenuCommand.Entry(2, MenuCommand.Mode + (int)mode)));
            Assert.Equal(mode, settings.Entries[2].Mode);
        }
    }

    [Fact]
    public void An_item_can_have_a_look_of_its_own_and_go_back_to_the_common_one()
    {
        var settings = WithDisk();
        string before = settings.Serialize();
        StripEntry Disk() => settings.Find("disk:A")!;
        void Check<T>(int first, Func<T?> chosen) where T : struct, Enum
        {
            foreach (var (index, value) in Enum.GetValues<T>().Index())
            {
                Assert.True(Apply(settings, MenuCommand.Entry(3, first + 1 + index), out string? outdated));
                Assert.Equal(value, chosen());
                Assert.Null(outdated); // the graph goes on with its values
            }
            Assert.False(Apply(settings, MenuCommand.Entry(3, first + 1 + Enum.GetValues<T>().Length)));
            Assert.True(Apply(settings, MenuCommand.Entry(3, first)));
            Assert.Null(chosen());
            Assert.Equal(before, settings.Serialize());
        }
        Check(MenuCommand.OwnStyle, () => Disk().Style);
        Check(MenuCommand.OwnGraph, () => Disk().Graph);
        Check(MenuCommand.OwnWidth, () => Disk().Width);
    }

    [Fact]
    public void A_sensor_is_added_under_the_entered_name_and_not_when_cancelled()
    {
        var settings = new AppSettings();
        Assert.False(Apply(settings, MenuCommand.Add + 1));
        Assert.Equal(3, settings.Entries.Count);
        (string, string) asked = default;
        Assert.True(MenuCommand.Apply(settings, MenuCommand.Add + 1, Sensors, (sensor, name) => { asked = (sensor, name); return "Voda"; }, out _));
        Assert.Equal(("board:1", "MB 1"), asked);
        Assert.Equal(("board:1", "Voda"), (settings.Entries[3].Id, settings.Entries[3].Name));
        Assert.False(Apply(settings, MenuCommand.Add + Sensors.Length, "Nothing is there"));
    }

    [Fact]
    public void An_added_sensor_can_be_renamed_limited_and_removed()
    {
        var settings = WithDisk();
        Assert.False(Apply(settings, MenuCommand.Entry(3, MenuCommand.Rename)));
        Assert.Equal("Disk", settings.Entries[3].Name);
        Assert.True(Apply(settings, MenuCommand.Entry(3, MenuCommand.Rename), "System"));
        Assert.Equal("System", settings.Entries[3].Name);
        foreach (var (index, limit) in StripEntry.LimitChoices.Index())
        {
            Assert.True(Apply(settings, MenuCommand.Entry(3, MenuCommand.Limit + index), out string? changed));
            Assert.Equal((limit, "disk:A"), (settings.Entries[3].Limit, changed));
        }
        Assert.True(Apply(settings, MenuCommand.Entry(3, MenuCommand.Remove), out string? removed));
        Assert.Equal("disk:A", removed);
        Assert.Equal(3, settings.Entries.Count);
    }

    [Theory]
    [InlineData(MenuCommand.Rename)]
    [InlineData(MenuCommand.Remove)]
    [InlineData(MenuCommand.Limit)]
    public void A_built_in_metric_cannot_be_renamed_limited_or_removed(int action)
    {
        var settings = new AppSettings();
        string before = settings.Serialize();
        Assert.False(Apply(settings, MenuCommand.Entry(0, action), "Name"));
        Assert.Equal(before, settings.Serialize());
    }
}
