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
        bool onlyNumbers = HasOnlyNumbers(settings, side);
        var texts = MenuTexts.For(settings.Language);
        nint menu = Native.CreatePopupMenu();
        for (int i = 0; i < settings.Entries.Count; i++) WriteEntry(menu, i, settings, marks, side);
        AddSensors(menu, settings, sensors, texts);
        AddSeparator(menu);
        AddChoices<StripPlacement>(menu, texts.Placement, MenuCommand.Placement, placement => texts.Name(placement, side), settings.Placement, canChoose: placement => hasTaskbar || !placement.IsOnTaskbar());
        AddChoices<StripStyle>(menu, texts.Look, MenuCommand.Style, texts.Name, settings.Style, enabled: !onlyNumbers);
        AddChoices<GraphStyle>(menu, texts.GraphType, MenuCommand.Graph, texts.Name, settings.Graph, enabled: HasGraphTypes(settings, side));
        AddChoices<StripWidth>(menu, texts.Width, MenuCommand.Width, texts.Name, settings.Width, enabled: !onlyNumbers);
        AddChoices<ColorTheme>(menu, texts.Colors, MenuCommand.Theme, texts.Name, settings.Theme);
        nint refresh = Native.CreatePopupMenu();
        foreach (var (i, ms) in AppSettings.RefreshChoices.Index())
            AddItem(refresh, MenuCommand.Refresh + i, ValueText.Seconds(ms, settings.Language), settings.RefreshMs == ms, radio: true);
        Native.AppendMenuW(menu, Native.MF_POPUP, refresh, texts.Refresh);
        AddChoices<Language>(menu, texts.LanguageMenu, MenuCommand.Language, MenuTexts.OwnName, settings.Language);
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
        bool onlyNumbers = HasOnlyNumbers(settings, side), hasGraph = HasGraphs(settings, side);
        bool stacked = onlyNumbers || settings.Placement == StripPlacement.Vertical;
        nint submenu = Native.CreatePopupMenu();
        AddItem(submenu, Command(MenuCommand.Show), texts.Show, entry.Visible);
        AddSeparator(submenu);
        AddItem(submenu, Command(MenuCommand.Mode + (int)DisplayMode.Number), texts.Number, entry.Mode == DisplayMode.Number, radio: true, enabled: hasGraph);
        AddItem(submenu, Command(MenuCommand.Mode + (int)DisplayMode.Graph), texts.Graph, entry.Mode == DisplayMode.Graph, radio: true, enabled: hasGraph);
        AddItem(submenu, Command(MenuCommand.Mode + (int)DisplayMode.Both), texts.NumberAndGraph, entry.Mode == DisplayMode.Both, radio: true, enabled: hasGraph);
        AddSeparator(submenu);
        AddItem(submenu, Command(MenuCommand.Left), stacked ? texts.MoveUp : texts.MoveLeft, false, enabled: settings.CanMove(entry.Id, -1));
        AddItem(submenu, Command(MenuCommand.Right), stacked ? texts.MoveDown : texts.MoveRight, false, enabled: settings.CanMove(entry.Id, 1));
        if (entry.Metric is null)
        {
            AddSeparator(submenu);
            AddItem(submenu, Command(MenuCommand.Rename), texts.Rename, false);
            nint limits = Native.CreatePopupMenu();
            foreach (var (choice, limit) in StripEntry.LimitChoices.Index())
                AddItem(limits, Command(MenuCommand.Limit + choice), $"{limit} °C", entry.Limit == limit, radio: true);
            Native.AppendMenuW(submenu, Native.MF_POPUP, limits, texts.RedFrom);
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
            int first = choices == 0 ? 0 : Native.GetMenuItemID(choices, 0);
            if (first >= MenuCommand.Entry(0, 0))
                for (int i = 0; i < Native.GetMenuItemCount(choices); i++)
                    if (Native.GetMenuItemID(choices, i) - MenuCommand.Entry(row, MenuCommand.Mode) is >= 0 and <= (int)DisplayMode.Both) SetState(choices, i, Native.MF_GRAYED, !HasGraphs(settings, side));
            int? chosen = first switch
            {
                MenuCommand.Style => (int)settings.Style,
                MenuCommand.Theme => (int)settings.Theme,
                MenuCommand.Graph => (int)settings.Graph,
                MenuCommand.Width => (int)settings.Width,
                _ => null,
            };
            if (chosen is null) continue;
            for (int i = 0; i < Native.GetMenuItemCount(choices); i++) SetState(choices, i, Native.MF_CHECKED, i == chosen);
            if (first == MenuCommand.Graph) SetState(menu, row, Native.MF_GRAYED, !HasGraphTypes(settings, side));
        }
    }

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

    private static bool HasGraphs(AppSettings settings, bool side) => !HasOnlyNumbers(settings, side) && settings.Style != StripStyle.Columns;

    /// <summary>Two looks have no graph, or only a thin bar.</summary>
    private static bool HasGraphTypes(AppSettings settings, bool side) => !HasOnlyNumbers(settings, side) && settings.Style is not (StripStyle.Big or StripStyle.Columns);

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

    /// <summary>A submenu in which exactly one item is chosen. Item commands follow the order of the enum.</summary>
    /// <param name="canChoose">By default everything can be chosen.</param>
    private static void AddChoices<T>(nint menu, string title, int firstCommand, Func<T, string> name, T current, bool enabled = true, Func<T, bool>? canChoose = null) where T : struct, Enum
    {
        nint submenu = Native.CreatePopupMenu();
        foreach (var (index, choice) in Enum.GetValues<T>().Index())
            AddItem(submenu, firstCommand + index, name(choice), EqualityComparer<T>.Default.Equals(choice, current), radio: true, enabled: canChoose?.Invoke(choice) != false);
        Native.AppendMenuW(menu, Native.MF_POPUP | (enabled ? 0 : Native.MF_GRAYED), submenu, title);
    }

    private static void AddItem(nint menu, int command, string text, bool isChecked, bool radio = false, bool enabled = true) =>
        Native.AppendMenuW(menu, Native.MF_STRING | (isChecked ? Native.MF_CHECKED : 0) | (radio ? Native.MFT_RADIOCHECK : 0) | (enabled ? 0 : Native.MF_GRAYED), command, text);

    private static void AddSeparator(nint menu) => Native.AppendMenuW(menu, Native.MF_SEPARATOR, 0, null);
}
