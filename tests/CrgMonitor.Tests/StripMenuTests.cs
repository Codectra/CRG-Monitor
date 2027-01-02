using System.Runtime.InteropServices;
using CrgMonitor;

/// <summary>Builds the real Windows menu, without showing it.</summary>
public partial class StripMenuTests
{
    private const uint ByPosition = 0x400, Grayed = 0x1, Checked = 0x8, Separator = 0x800;

    private sealed record Item(string Text, int Command, uint State, List<Item> Children)
    {
        public bool Enabled => (State & Grayed) == 0;
        public bool IsChecked => (State & Checked) != 0;
        public IEnumerable<Item> Leaves => Children.Count == 0 ? [this] : Children.SelectMany(child => child.Leaves);
    }

    private static readonly SensorReading[] Sensors = [new("temp:cpu", 50), new("disk:R&D disk", 40), new("board:1", 30.5, "Thermistor 0")];

    private static T WithMenu<T>(AppSettings settings, SensorReading[] sensors, Func<nint, MenuMarks, T> use, bool autostart = false, Version? newVersion = null, bool canUpdate = true, bool side = false, bool hasTaskbar = true)
    {
        using var marks = new MenuMarks(1.5);
        nint menu = StripMenu.Create(settings, sensors, marks, autostart, newVersion, canUpdate, side, hasTaskbar);
        try { return use(menu, marks); }
        finally { Native.DestroyMenu(menu); }
    }

    private static List<Item> Read(AppSettings settings, SensorReading[]? sensors = null, bool autostart = false, bool side = false) =>
        WithMenu(settings, sensors ?? Sensors, (menu, _) => ReadItems(menu), autostart, side: side);

    private static List<Item> ReadWithUpdate(Language language = Language.English, bool canUpdate = true) =>
        WithMenu(new() { Language = language }, Sensors, (menu, _) => ReadItems(menu), newVersion: new(1, 10, 0), canUpdate: canUpdate);

    private static List<Item> ReadItems(nint menu)
    {
        var items = new List<Item>();
        for (int i = 0; i < GetMenuItemCount(menu); i++)
        {
            nint submenu = GetSubMenu(menu, i);
            // With a submenu the state also holds the number of its items.
            uint state = GetMenuState(menu, i, ByPosition) & (submenu == 0 ? uint.MaxValue : 0xFF);
            if (submenu == 0 && (state & Separator) != 0) continue;
            var text = new char[200];
            int length = GetMenuStringW(menu, i, text, text.Length, ByPosition);
            items.Add(new(new(text, 0, length), submenu == 0 ? GetMenuItemID(menu, i) : 0, state, submenu == 0 ? [] : ReadItems(submenu)));
        }
        return items;
    }

    private static string Describe(List<Item> items, string indent = "") =>
        string.Concat(items.Select(item => $"{indent}{item.Text} #{item.Command} {item.State:X}\n{Describe(item.Children, indent + "  ")}"));

    private static AppSettings WithDisk()
    {
        var settings = new AppSettings();
        settings.Add("disk:R&D disk", "R&D");
        return settings;
    }

    public static TheoryData<Language> Languages => new(Enum.GetValues<Language>());

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_row_has_a_text_and_a_command_of_its_own(Language language)
    {
        var settings = WithDisk();
        settings.Language = language;
        var leaves = Read(settings).SelectMany(item => item.Leaves).ToArray();
        Assert.All(leaves, item => Assert.False(string.IsNullOrWhiteSpace(item.Text)));
        Assert.All(leaves, item => Assert.True(item.Command > 0));
        Assert.Equal(leaves.Length, leaves.Select(item => item.Command).Distinct().Count());
    }

    [Fact]
    public void Every_enabled_row_does_something_and_a_chosen_one_is_then_checked()
    {
        // The window itself handles these, they change no settings.
        foreach (var item in Read(WithDisk()).SelectMany(item => item.Leaves).Where(item => item.Enabled && item.Command is not (MenuCommand.Autostart or MenuCommand.Exit or MenuCommand.Support or MenuCommand.Report or MenuCommand.CheckNow)))
        {
            var settings = WithDisk();
            Assert.True(MenuCommand.Apply(settings, item.Command, Sensors, (_, name) => name + "!", out _), item.Text);
            bool isChoice = item.Command is >= MenuCommand.Refresh and < MenuCommand.Add || MenuCommand.IsAppearance(item.Command);
            if (isChoice) Assert.True(Read(settings).SelectMany(row => row.Leaves).Single(row => row.Command == item.Command).IsChecked, item.Text);
        }
    }

    /// <summary>Most of the languages write a comma in a number.</summary>
    [Theory]
    [InlineData(Language.English, "0.5 s")]
    [InlineData(Language.Chinese, "0.5 s")]
    [InlineData(Language.Japanese, "0.5 s")]
    [InlineData(Language.Slovak, "0,5 s")]
    [InlineData(Language.German, "0,5 s")]
    public void The_strip_can_refresh_from_twice_a_second_to_every_ten_seconds(Language language, string text)
    {
        var settings = new AppSettings { Language = language, RefreshMs = 500 };
        var refresh = Read(settings).Single(row => row.Text == MenuTexts.For(language).Refresh);
        Assert.Equal([text, "1 s", "2 s", "5 s", "10 s"], refresh.Leaves.Select(row => row.Text));
        Assert.Equal([true, false, false, false, false], refresh.Leaves.Select(row => row.IsChecked));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Only_a_portable_copy_offers_to_read_temperatures_as_administrator(bool on)
    {
        var (reader, hasService) = (PortableTemperatures.Reader, PortableTemperatures.HasService);
        var settings = new AppSettings { AdminTemperatures = on };
        Assert.DoesNotContain(Read(settings), row => row.Command == MenuCommand.AdminTemperatures);
        try
        {
            (AppData.IsPortable, PortableTemperatures.Reader, PortableTemperatures.HasService) = (true, Environment.ProcessPath!, () => false);
            var rows = Read(settings);
            var row = rows.Single(row => row.Command == MenuCommand.AdminTemperatures);
            Assert.Equal((MenuTexts.For(Language.English).AdminTemperatures, on), (row.Text, row.IsChecked));
            Assert.Equal(MenuCommand.Temperatures, rows[rows.IndexOf(row) - 1].Command);
            Assert.True(MenuCommand.Apply(settings, row.Command, Sensors, (_, _) => null, out _));
            Assert.Equal(!on, settings.AdminTemperatures);
        }
        finally { (AppData.IsPortable, PortableTemperatures.Reader, PortableTemperatures.HasService) = (false, reader, hasService); }
    }

    /// <summary>Everything that is only on or off is in one place, between two lines.</summary>
    [Fact]
    public void The_switches_are_together_and_separated_from_the_rest()
    {
        var commands = WithMenu(new(), Sensors, (menu, _) => Enumerable.Range(0, GetMenuItemCount(menu)).Select(i => GetMenuItemID(menu, i)).ToList());
        int first = commands.IndexOf(MenuCommand.Temperatures);
        Assert.Equal([0, MenuCommand.Temperatures, MenuCommand.Autostart, MenuCommand.CheckForUpdates, 0], commands.Skip(first - 1).Take(5)); // a line has no command
    }

    [Fact]
    public void Items_are_marked_by_whether_they_are_on_the_strip()
    {
        var settings = WithDisk();
        settings.Update(settings.Entries[1] with { Visible = false });
        var rows = Read(settings);
        Assert.Equal(["CPU", "GPU", "RAM", "R&&D"], rows.Take(4).Select(row => row.Text));
        Assert.Equal([true, false, true, true], rows.Take(4).Select(row => row.IsChecked));
    }

    [Fact]
    public void Sensors_are_offered_with_their_values_unless_they_are_already_used()
    {
        var settings = WithDisk();
        var offered = Read(settings).Single(row => row.Text == MenuTexts.For(Language.English).AddTemperature);
        Assert.Equal(["CPU\t50°", "R&&D disk\t40°", "Motherboard 1: Thermistor 0\t31°"], offered.Children.Select(row => row.Text.Replace(" °C", "°").Replace("°C", "°")));
        Assert.Equal([true, false, true], offered.Children.Select(row => row.Enabled));
        Assert.Equal([false, true, false], offered.Children.Select(row => row.IsChecked));
    }

    [Fact]
    public void Nothing_can_be_added_without_sensors_or_when_the_strip_is_full()
    {
        string title = MenuTexts.For(Language.English).AddTemperature;
        Assert.False(Read(new(), []).Single(row => row.Text == title).Enabled);
        var full = new AppSettings();
        for (int i = 1; i <= AppSettings.MaxAdded; i++) full.Add(SensorId.Board(i), "");
        Assert.False(Read(full).Single(row => row.Text == title).Enabled);
    }

    [Theory]
    [InlineData(StripStyle.Line, true, true)]
    [InlineData(StripStyle.Big, true, false)]
    [InlineData(StripStyle.Columns, false, false)]
    public void Choices_without_an_effect_are_disabled(StripStyle style, bool modes, bool graphs)
    {
        var rows = Read(new() { Style = style });
        Assert.Equal((true, graphs, true), (Row(rows, "Look").Enabled, Row(rows, "Graph type").Enabled, Row(rows, "Width").Enabled));
        Assert.Equal((true, graphs, true, modes), LooksOf(rows[0]));
    }

    private static Item Row(List<Item> rows, string text) => rows.Single(row => row.Text == text);

    /// <summary>What can be chosen for one item.</summary>
    private static (bool Look, bool Graph, bool Width, bool Content) LooksOf(Item item) =>
        (Row(item.Children, "Look").Enabled, Row(item.Children, "Graph type").Enabled, Row(item.Children, "Width").Enabled, Row(item.Children, "Content").Enabled);

    [Fact]
    public void Every_item_can_have_a_look_of_its_own()
    {
        var settings = WithDisk();
        settings.Update(settings.Entries[3] with { Style = StripStyle.Big, Width = StripWidth.Narrow, Mode = DisplayMode.Number });
        foreach (var (index, item) in Read(settings).Take(4).Index())
        {
            string[] rows = ["Show", "Look", "Graph type", "Width", "Content", "Move left", "Move right"];
            Assert.Equal(rows, item.Children.Take(rows.Length).Select(row => row.Text));
            void Check(string row, string chosen, params string[] choices)
            {
                var all = Row(item.Children, row).Children;
                Assert.Equal(choices, all.Select(choice => choice.Text));
                Assert.Equal([chosen], all.Where(choice => choice.IsChecked).Select(choice => choice.Text));
            }
            bool disk = index == 3;
            Check("Look", disk ? "Large percentages" : "Same as the strip", "Same as the strip", "Text above the graph", "Large percentages", "Text over the graph", "Vertical name", "Numbers only");
            Check("Graph type", "Same as the strip", "Same as the strip", "Area with line", "Area", "Line", "Bars", "Blocks");
            Check("Width", disk ? "Narrow" : "Same as the strip", "Same as the strip", "Narrow", "Normal", "Wide");
            Check("Content", disk ? "Number" : "Number and graph", "Number", "Graph", "Number and graph");
        }
    }

    [Fact]
    public void What_has_an_effect_depends_on_the_look_of_the_item()
    {
        var settings = new AppSettings { Style = StripStyle.Columns };
        settings.Update(settings.Entries[0] with { Style = StripStyle.Line });
        settings.Update(settings.Entries[1] with { Style = StripStyle.Big });
        var rows = Read(settings);
        Assert.Equal([(true, true, true, true), (true, false, true, true), (true, false, true, false)], rows.Take(3).Select(LooksOf));
        Assert.True(Row(rows, "Graph type").Enabled); // the first item has the type of the whole strip
        settings.Update(settings.Entries[0] with { Graph = GraphStyle.Bars });
        Assert.False(Row(Read(settings), "Graph type").Enabled);
        settings.Update(settings.Entries[0] with { Mode = DisplayMode.Number });
        Assert.Equal((true, false, true, true), LooksOf(Read(settings)[0])); // there is no graph
    }

    [Fact]
    public void The_ends_of_the_strip_cannot_be_moved_further()
    {
        var rows = Read(new());
        bool CanMove(int index, int action) => rows[index].Children.Single(row => row.Command == MenuCommand.Entry(index, action)).Enabled;
        Assert.Equal([false, true, true, true, true, false], new[] { CanMove(0, MenuCommand.Left), CanMove(0, MenuCommand.Right), CanMove(1, MenuCommand.Left), CanMove(1, MenuCommand.Right), CanMove(2, MenuCommand.Left), CanMove(2, MenuCommand.Right) });
    }

    [Theory]
    [InlineData(StripPlacement.TaskbarStart, false, "Move left", "Move right")]
    [InlineData(StripPlacement.TaskbarEnd, false, "Move left", "Move right")]
    [InlineData(StripPlacement.Horizontal, false, "Move left", "Move right")]
    [InlineData(StripPlacement.Vertical, false, "Move up", "Move down")]
    [InlineData(StripPlacement.TaskbarStart, true, "Move up", "Move down")]
    [InlineData(StripPlacement.TaskbarEnd, true, "Move up", "Move down")]
    [InlineData(StripPlacement.Horizontal, true, "Move left", "Move right")]
    [InlineData(StripPlacement.Vertical, true, "Move up", "Move down")]
    public void Items_move_in_the_direction_in_which_they_are_shown(StripPlacement placement, bool side, string back, string forward)
    {
        var rows = Read(new() { Placement = placement }, side: side);
        string Text(int action) => rows[1].Children.Single(row => row.Command == MenuCommand.Entry(1, action)).Text;
        Assert.Equal((back, forward), (Text(MenuCommand.Left), Text(MenuCommand.Right)));
        Assert.Equal((int)placement, rows.Single(row => row.Text == "Placement").Children.FindIndex(row => row.IsChecked));
    }

    [Fact]
    public void The_places_are_named_by_the_edge_at_which_the_taskbar_is()
    {
        string[] Places(bool side) => Read(new(), side: side).Single(row => row.Text == "Placement").Children.Select(row => row.Text).ToArray();
        Assert.Equal(["On the taskbar, left", "On the taskbar, center", "On the taskbar, right", "Floating, horizontal", "Floating, vertical"], Places(side: false));
        Assert.Equal(["On the taskbar, top", "On the taskbar, center", "On the taskbar, bottom", "Floating, horizontal", "Floating, vertical"], Places(side: true));
    }

    /// <summary>Choosing a place on a taskbar that another program hides would do nothing. The mark stays, the strip goes back there with the taskbar.</summary>
    [Fact]
    public void Without_a_taskbar_only_the_floating_places_can_be_chosen()
    {
        foreach (var placement in Enum.GetValues<StripPlacement>())
            foreach (bool hasTaskbar in (bool[])[true, false])
            {
                var row = WithMenu(new() { Placement = placement }, Sensors, (menu, _) => ReadItems(menu), hasTaskbar: hasTaskbar).Single(row => row.Text == "Placement");
                Assert.True(row.Enabled);
                Assert.Equal([hasTaskbar, hasTaskbar, hasTaskbar, true, true], row.Children.Select(choice => choice.Enabled));
                Assert.Equal((int)placement, row.Children.FindIndex(choice => choice.IsChecked));
            }
    }

    /// <summary>There are always only numbers, so a look or a graph would change nothing.</summary>
    [Fact]
    public void On_a_taskbar_at_a_side_the_menu_does_not_offer_looks()
    {
        foreach (var placement in Enum.GetValues<StripPlacement>())
            foreach (bool side in (bool[])[false, true])
            {
                var rows = Read(new() { Placement = placement }, side: side);
                bool offered = !(side && placement.IsOnTaskbar());
                foreach (string row in (string[])["Look", "Graph type", "Width"]) Assert.Equal(offered, rows.Single(item => item.Text == row).Enabled);
                foreach (string row in (string[])["Placement", "Colors"]) Assert.True(rows.Single(item => item.Text == row).Enabled);
                Assert.Equal((offered, offered, offered, offered), LooksOf(rows[0]));
            }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Shows_whether_the_program_starts_with_windows(bool autostart) =>
        Assert.Equal(autostart, Read(new(), autostart: autostart).Single(row => row.Command == MenuCommand.Autostart).IsChecked);

    [Theory]
    [MemberData(nameof(Languages))]
    public void Reporting_a_problem_is_offered_in_every_language_right_above_the_version(Language language)
    {
        var rows = Read(new() { Language = language });
        var row = rows.Single(row => row.Command == MenuCommand.Report);
        Assert.Equal(MenuTexts.For(language).ReportProblem, row.Text);
        Assert.True(row.Enabled);
        Assert.Equal(MenuCommand.Version, rows[rows.IndexOf(row) + 1].Command);
    }

    [Fact]
    public void The_running_version_is_always_there_and_does_nothing()
    {
        var row = Read(new()).Single(row => row.Command == MenuCommand.Version);
        Assert.Equal("CRG Monitor " + Update.CurrentVersionText, row.Text);
        Assert.False(row.Enabled);
        Assert.DoesNotContain(Read(new()), row => row.Command == MenuCommand.Update);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void A_new_version_is_offered_in_bold_right_under_the_running_one(Language language)
    {
        var rows = ReadWithUpdate(language);
        Assert.Equal([MenuCommand.CheckForUpdates, MenuCommand.Report, MenuCommand.Version, MenuCommand.Update, MenuCommand.Support, MenuCommand.Exit], rows.TakeLast(6).Select(row => row.Command));
        Assert.Contains("1.10.0", rows[^3].Text);
        Assert.DoesNotContain("{", rows[^3].Text);
        Assert.True(rows[^3].Enabled);
        Assert.Equal(MenuCommand.Update, WithMenu(new(), Sensors, (menu, _) => GetMenuDefaultItem(menu, 0, 0), newVersion: new(1, 10, 0)));
        Assert.Equal(-1, WithMenu(new(), Sensors, (menu, _) => GetMenuDefaultItem(menu, 0, 0)));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Support_is_offered_right_above_the_exit_and_can_always_be_clicked(Language language)
    {
        foreach (var rows in new[] { Read(new() { Language = language }), ReadWithUpdate(language) })
        {
            Assert.Equal([MenuCommand.Support, MenuCommand.Exit], rows.TakeLast(2).Select(row => row.Command));
            Assert.Equal(MenuTexts.For(language).Support, rows[^2].Text);
            Assert.True(rows[^2].Enabled);
            Assert.False(rows[^2].IsChecked);
        }
    }

    [Fact]
    public void Support_has_the_logo_where_other_rows_have_their_check_marks()
    {
        var (shown, logo) = WithMenu(new(), Sensors, (menu, marks) => (Picture(menu, MenuCommand.Support), marks.Logo));
        Assert.NotEqual(0, logo);
        Assert.Equal(logo, shown);
    }

    /// <summary>The picture that Windows shows at the left edge of an unchecked row.</summary>
    private static nint Picture(nint menu, int command)
    {
        var info = new MenuItemInfo { Size = Marshal.SizeOf<MenuItemInfo>(), Mask = 0x8 /* MIIM_CHECKMARKS */ };
        Assert.True(GetMenuItemInfoW(menu, command, false, ref info));
        return info.Unchecked;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MenuItemInfo
    {
        public int Size;
        public uint Mask, Type, State, Id;
        public nint Submenu, Checked, Unchecked, Data, TypeData;
        public uint Length;
        public nint Bitmap;
    }

    [Fact]
    public void A_running_update_cannot_be_started_again() => Assert.False(ReadWithUpdate(canUpdate: false)[^3].Enabled);

    /// <summary>When a newer version is already known, its row is in the same place instead.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void Updates_can_be_checked_by_hand_right_under_the_running_version(Language language)
    {
        foreach (bool automatic in (bool[])[true, false])
        {
            var rows = Read(new() { Language = language, CheckForUpdates = automatic });
            Assert.Equal([MenuCommand.Report, MenuCommand.Version, MenuCommand.CheckNow, MenuCommand.Support, MenuCommand.Exit], rows.TakeLast(5).Select(row => row.Command));
            Assert.Equal((MenuTexts.For(language).CheckNow, true), (rows[^3].Text, rows[^3].Enabled));
        }
        Assert.DoesNotContain(ReadWithUpdate(language), row => row.Command == MenuCommand.CheckNow);
        Assert.False(WithMenu(new(), Sensors, (menu, _) => ReadItems(menu), canUpdate: false)[^3].Enabled); // it runs already
    }

    [Fact]
    public void Looking_for_updates_is_on_and_can_be_turned_off()
    {
        var settings = new AppSettings();
        bool IsChecked() => Read(settings).Single(row => row.Command == MenuCommand.CheckForUpdates).IsChecked;
        Assert.True(IsChecked());
        Assert.True(MenuCommand.Apply(settings, MenuCommand.CheckForUpdates, Sensors, (_, _) => null, out _));
        Assert.False(IsChecked());
    }

    [Fact]
    public void After_dragging_the_rewritten_rows_match_a_new_menu()
    {
        var settings = WithDisk();
        var rewritten = WithMenu(settings, Sensors, (menu, marks) =>
        {
            settings.MoveTo(3, 0);
            for (int i = 0; i <= 3; i++) StripMenu.WriteEntry(menu, i, settings, marks, side: false, replace: true);
            return ReadItems(menu);
        });
        Assert.Equal(["R&&D", "CPU", "GPU", "RAM"], rewritten.Take(4).Select(row => row.Text));
        Assert.Equal(Describe(Read(settings)), Describe(rewritten));
    }

    /// <summary>For example two looks have no graph, so its types and the graphs of the items turn gray.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void After_a_choice_an_open_menu_matches_a_new_one(bool side)
    {
        var settings = WithDisk();
        WithMenu(settings, Sensors, (menu, marks) =>
        {
            foreach (int command in Enumerable.Range(0, MenuCommand.Entry(4, 0)).Where(MenuCommand.IsAppearance).SelectMany(command => (int[])[command, MenuCommand.Style]))
            {
                MenuCommand.Apply(settings, command, Sensors, (_, _) => null, out _);
                StripMenu.Refresh(menu, settings, side);
                Assert.Equal(Describe(Read(settings, side: side)), Describe(ReadItems(menu)));
            }
            return 0;
        }, side: side);
    }

    /// <summary>The strip adds a disk by itself as soon as it finds one.</summary>
    [Fact]
    public void An_item_added_while_the_menu_is_open_takes_no_other_row()
    {
        var settings = new AppSettings();
        var rows = WithMenu(settings, Sensors, (menu, _) =>
        {
            settings.Add("disk:R&D disk", "R&D");
            settings.Style = StripStyle.Columns;
            StripMenu.Refresh(menu, settings, side: false);
            return ReadItems(menu);
        });
        Assert.Equal(["CPU", "GPU", "RAM", "Add temperature"], rows.Take(4).Select(row => row.Text));
        Assert.All(rows.Take(3), row => Assert.Equal((true, false, true, false), LooksOf(row)));
    }

    [Fact]
    public void Opening_the_menu_again_and_again_leaves_nothing_behind()
    {
        var settings = WithDisk();
        void OpenAndDrag() => WithMenu(settings, Sensors, (menu, marks) =>
        {
            for (int i = 0; i < settings.Entries.Count; i++) StripMenu.WriteEntry(menu, i, settings, marks, side: false, replace: true);
            return 0;
        });
        for (int i = 0; i < 5; i++) OpenAndDrag();
        var before = Resources.Count();
        for (int i = 0; i < 100; i++) OpenAndDrag();
        var after = Resources.Count();
        Assert.InRange(after.Gdi, 0, before.Gdi + 5);
        Assert.InRange(after.User, 0, before.User + 5);
    }

    [LibraryImport("user32")]
    private static partial int GetMenuItemCount(nint menu);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMenuItemInfoW(nint menu, int item, [MarshalAs(UnmanagedType.Bool)] bool byPosition, ref MenuItemInfo info);
    [LibraryImport("user32")]
    private static partial int GetMenuDefaultItem(nint menu, uint byPosition, uint flags);
    [LibraryImport("user32")]
    private static partial nint GetSubMenu(nint menu, int position);
    [LibraryImport("user32")]
    private static partial int GetMenuItemID(nint menu, int position);
    [LibraryImport("user32")]
    private static partial uint GetMenuState(nint menu, int item, uint flags);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetMenuStringW(nint menu, int item, [Out] char[] text, int length, uint flags);
}
