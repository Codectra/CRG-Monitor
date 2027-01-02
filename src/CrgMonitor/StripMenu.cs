using System.Runtime.InteropServices;
using CrgMonitor.Core;

namespace CrgMonitor;

/// <summary>Builds the menu of the strip. MenuCommand knows what its items do.</summary>
internal static class StripMenu
{
    /// <summary>The caller has to destroy the menu, and the marks only after it.</summary>
    /// <param name="newVersion">Null when there is nothing to update to.</param>
    /// <param name="canUpdate">False while a check or an update runs.</param>
    /// <param name="side">The taskbar is at the left or the right edge of the screen.</param>
    /// <param name="hasTaskbar">False while another program hides the taskbar, so the strip can only float.</param>
    public static nint Create(AppSettings settings, SensorReading[] sensors, MenuMarks marks, bool autostart, Version? newVersion = null, bool canUpdate = true, bool side = false, bool hasTaskbar = true)
    {
        var texts = MenuTexts.For(settings.Language);
        nint menu = Native.CreatePopupMenu();
        for (int i = 0; i < settings.Entries.Count; i++) WriteEntry(menu, i, settings, marks, side);
        AddSensors(menu, settings, sensors, texts);
        AddSeparator(menu);
        AddChoices(menu, texts.Placement, MenuCommand.Placement, Names<StripPlacement>(placement => texts.Name(placement, side)), (int)settings.Placement,
            canChoose: placement => hasTaskbar || !((StripPlacement)placement).IsOnTaskbar());
        AddLooks(menu, texts.Look, MenuCommand.Style, Names<StripStyle>(texts.Name), settings, side);
        AddLooks(menu, texts.GraphType, MenuCommand.Graph, Names<GraphStyle>(texts.Name), settings, side);
        AddLooks(menu, texts.Width, MenuCommand.Width, Names<StripWidth>(texts.Name), settings, side);
        AddLooks(menu, texts.Colors, MenuCommand.Theme, Names<ColorTheme>(texts.Name), settings, side);
        AddChoices(menu, texts.Refresh, MenuCommand.Refresh, AppSettings.RefreshChoices.Select(ms => ValueText.Seconds(ms, settings.Language)), Array.IndexOf(AppSettings.RefreshChoices, settings.RefreshMs));
        AddChoices(menu, texts.LanguageMenu, MenuCommand.Language, Names<Language>(MenuTexts.OwnName), (int)settings.Language);
        AddSeparator(menu);
        AddItem(menu, MenuCommand.Temperatures, texts.Temperatures, settings.ShowTemperatures);
        if (PortableTemperatures.IsOffered(settings.AdminTemperatures)) AddItem(menu, MenuCommand.AdminTemperatures, texts.AdminTemperatures, settings.AdminTemperatures);
        AddItem(menu, MenuCommand.Autostart, texts.Autostart, autostart);
        AddItem(menu, MenuCommand.CheckForUpdates, texts.CheckForUpdates, settings.CheckForUpdates);
        AddSeparator(menu);
        AddItem(menu, MenuCommand.Report, texts.ReportProblem, false);
        AddItem(menu, MenuCommand.Version, "CRG Monitor " + Update.CurrentVersionText, false, enabled: false);
        if (newVersion is null) AddItem(menu, MenuCommand.CheckNow, texts.CheckNow, false, enabled: canUpdate);
        else
        {
            AddItem(menu, MenuCommand.Update, string.Format(texts.UpdateTo, newVersion.ToString(3)), false, enabled: canUpdate);
            Native.SetMenuDefaultItem(menu, MenuCommand.Update, 0); // bold
        }
        AddItem(menu, MenuCommand.Support, texts.Support, false);
        Native.SetMenuItemBitmaps(menu, MenuCommand.Support, 0, marks.Logo, marks.Logo);
        AddItem(menu, MenuCommand.Exit, texts.Exit, false);
        foreach (int item in (int[])[MenuCommand.Temperatures, MenuCommand.AdminTemperatures, MenuCommand.Autostart, MenuCommand.CheckForUpdates]) Native.SetMenuItemBitmaps(menu, item, 0, 0, marks.Check);
        return menu;
    }

    /// <summary>Writes the row of one item with its submenu. The rows have the same order as the items on the strip.</summary>
    /// <param name="side">The taskbar is at the left or the right edge of the screen.</param>
    /// <param name="replace">The row exists already. Windows then destroys its old submenu.</param>
    public static void WriteEntry(nint menu, int index, AppSettings settings, MenuMarks marks, bool side, bool replace = false)
    {
        var texts = MenuTexts.For(settings.Language);
        var entry = settings.Entries[index];
        int Command(int action) => MenuCommand.Entry(index, action);
        bool stacked = HasOnlyNumbers(settings, side) || settings.Placement == StripPlacement.Vertical;
        nint submenu = Native.CreatePopupMenu();
        AddItem(submenu, Command(MenuCommand.Show), texts.Show, entry.Visible);
        AddSeparator(submenu);
        AddLooks(submenu, texts.Look, Command(MenuCommand.OwnStyle), [texts.AsStrip, .. Names<StripStyle>(texts.Name)], settings, side);
        AddLooks(submenu, texts.GraphType, Command(MenuCommand.OwnGraph), [texts.AsStrip, .. Names<GraphStyle>(texts.Name)], settings, side);
        AddLooks(submenu, texts.Width, Command(MenuCommand.OwnWidth), [texts.AsStrip, .. Names<StripWidth>(texts.Name)], settings, side);
        AddLooks(submenu, texts.Content, Command(MenuCommand.Mode), [texts.Number, texts.Graph, texts.NumberAndGraph], settings, side);
        AddSeparator(submenu);
        AddItem(submenu, Command(MenuCommand.Left), stacked ? texts.MoveUp : texts.MoveLeft, false, enabled: settings.CanMove(entry.Id, -1));
        AddItem(submenu, Command(MenuCommand.Right), stacked ? texts.MoveDown : texts.MoveRight, false, enabled: settings.CanMove(entry.Id, 1));
        if (entry.Metric is null)
        {
            AddSeparator(submenu);
            AddItem(submenu, Command(MenuCommand.Rename), texts.Rename, false);
            AddChoices(submenu, texts.RedFrom, Command(MenuCommand.Limit), StripEntry.LimitChoices.Select(limit => $"{limit} °C"), Array.IndexOf(StripEntry.LimitChoices, entry.Limit));
            AddItem(submenu, Command(MenuCommand.Remove), texts.Remove, false);
        }
        uint flags = Native.MF_POPUP | (entry.Visible ? Native.MF_CHECKED : 0);
        if (replace) Native.ModifyMenuW(menu, index, Native.MF_BYPOSITION | flags, submenu, Escape(entry.Title));
        else Native.AppendMenuW(menu, flags, submenu, Escape(entry.Title));
        Native.SetMenuItemBitmaps(menu, index, Native.MF_BYPOSITION, marks.Grip, marks.CheckedGrip);
    }

    /// <summary>Brings an open menu up to date after a choice of the appearance.</summary>
    public static void Refresh(nint menu, AppSettings settings, bool side)
    {
        for (int row = 0; row < Native.GetMenuItemCount(menu); row++)
        {
            nint choices = Native.GetSubMenu(menu, row);
            if (choices == 0) continue;
            if (LooksAt(Native.GetMenuItemID(choices, 0), settings, side) is not var (chosen, enabled))
            {
                Refresh(choices, settings, side); // the looks of an item are one level deeper
                continue;
            }
            for (int i = 0; i < Native.GetMenuItemCount(choices); i++) SetState(choices, i, Native.MF_CHECKED, i == chosen);
            SetState(menu, row, Native.MF_GRAYED, !enabled);
        }
    }

    /// <summary>Which choice of the appearance is chosen in a submenu, and whether choosing there has any effect. Null for every other submenu.</summary>
    /// <param name="first">The first command of the submenu.</param>
    private static (int Chosen, bool Enabled)? LooksAt(int first, AppSettings settings, bool side)
    {
        bool looks = !HasOnlyNumbers(settings, side);
        if (MenuCommand.OfEntry(first) is not var (index, action))
            return first switch
            {
                MenuCommand.Style => ((int)settings.Style, looks),
                MenuCommand.Graph => ((int)settings.Graph, looks && (HasGraphTypes(settings.Style) || settings.Entries.Any(HasCommonGraphType))),
                MenuCommand.Width => ((int)settings.Width, looks),
                MenuCommand.Theme => ((int)settings.Theme, true),
                _ => null,
            };
        var entry = settings.Entries[index];
        var style = entry.Style ?? settings.Style;
        return action switch
        {
            // Before the looks there is the one of the whole strip.
            MenuCommand.OwnStyle => (1 + (int?)entry.Style ?? 0, looks),
            MenuCommand.OwnGraph => (1 + (int?)entry.Graph ?? 0, looks && HasGraphTypes(style) && entry.Mode != DisplayMode.Number),
            MenuCommand.OwnWidth => (1 + (int?)entry.Width ?? 0, looks),
            MenuCommand.Mode => ((int)entry.Mode, looks && style != StripStyle.Columns),
            _ => null,
        };
    }

    /// <summary>The item has a graph because of its own look, and the type of that graph is the one of the whole strip.</summary>
    private static bool HasCommonGraphType(StripEntry entry) => entry is { Visible: true, Graph: null, Style: { } style } && HasGraphTypes(style);

    /// <summary>Unlike CheckMenuItem and EnableMenuItem this also draws the item again when its menu is open.</summary>
    private static void SetState(nint menu, int position, uint flag, bool on)
    {
        var info = new MenuItemInfo { Size = Marshal.SizeOf<MenuItemInfo>(), Mask = Native.MIIM_STATE };
        if (!Native.GetMenuItemInfoW(menu, position, true, ref info)) return;
        uint state = on ? info.State | flag : info.State & ~flag;
        if (state == info.State) return;
        info.State = state;
        Native.SetMenuItemInfoW(menu, position, true, info);
    }

    /// <summary>Two looks have no graph, or only a thin bar.</summary>
    private static bool HasGraphTypes(StripStyle style) => style is not (StripStyle.Big or StripStyle.Columns);

    /// <summary>A taskbar at a side of the screen has no room for anything else, whatever look is chosen.</summary>
    private static bool HasOnlyNumbers(AppSettings settings, bool side) => side && settings.Placement.IsOnTaskbar();

    /// <summary>Offers every sensor with its current value. The ones that are already on the strip are only marked.</summary>
    private static void AddSensors(nint menu, AppSettings settings, SensorReading[] sensors, MenuTexts texts)
    {
        nint submenu = Native.CreatePopupMenu();
        foreach (var (index, sensor) in sensors.Index())
        {
            bool used = settings.Find(sensor.Id) is not null;
            AddItem(submenu, MenuCommand.Add + index, Escape(sensor.Title(texts.Motherboard)) + "\t" + ValueText.Temperature(sensor.Celsius), used, enabled: !used);
        }
        Native.AppendMenuW(menu, Native.MF_POPUP | (sensors.Length > 0 && settings.CanAdd ? 0 : Native.MF_GRAYED), submenu, texts.AddTemperature);
    }

    /// <summary>In a menu a single ampersand would underline the next letter.</summary>
    private static string Escape(string text) => text.Replace("&", "&&");

    private static IEnumerable<string> Names<T>(Func<T, string> name) where T : struct, Enum => Enum.GetValues<T>().Select(name);

    /// <summary>A submenu with choices of the appearance, as Refresh leaves it.</summary>
    private static void AddLooks(nint menu, string title, int firstCommand, IEnumerable<string> choices, AppSettings settings, bool side)
    {
        var (chosen, enabled) = LooksAt(firstCommand, settings, side)!.Value;
        AddChoices(menu, title, firstCommand, choices, chosen, enabled);
    }

    /// <summary>A submenu in which exactly one item is chosen. Its commands follow each other.</summary>
    /// <param name="canChoose">By default everything can be chosen.</param>
    private static void AddChoices(nint menu, string title, int firstCommand, IEnumerable<string> choices, int chosen, bool enabled = true, Func<int, bool>? canChoose = null)
    {
        nint submenu = Native.CreatePopupMenu();
        foreach (var (index, choice) in choices.Index())
            AddItem(submenu, firstCommand + index, choice, index == chosen, radio: true, enabled: canChoose?.Invoke(index) != false);
        Native.AppendMenuW(menu, Native.MF_POPUP | (enabled ? 0 : Native.MF_GRAYED), submenu, title);
    }

    private static void AddItem(nint menu, int command, string text, bool isChecked, bool radio = false, bool enabled = true) =>
        Native.AppendMenuW(menu, Native.MF_STRING | (isChecked ? Native.MF_CHECKED : 0) | (radio ? Native.MFT_RADIOCHECK : 0) | (enabled ? 0 : Native.MF_GRAYED), command, text);

    private static void AddSeparator(nint menu) => Native.AppendMenuW(menu, Native.MF_SEPARATOR, 0, null);
}
