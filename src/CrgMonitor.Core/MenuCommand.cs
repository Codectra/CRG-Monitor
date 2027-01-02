namespace CrgMonitor.Core;

/// <summary>
/// The numbers of menu items and what choosing them does to the settings.
/// Items that belong together have numbers in a row, in the order of their enum or list.
/// </summary>
public static class MenuCommand
{
    public const int Temperatures = 1, Autostart = 2, Exit = 3, CheckForUpdates = 4, Update = 5, Version = 6, Support = 7, Report = 8, AdminTemperatures = 9;
    public const int CheckNow = 200;
    /// <summary>The first number of each group.</summary>
    public const int Refresh = 10, Style = 20, Theme = 30, Graph = 40, Width = 50, Language = 60, Placement = 100, Add = 500;
    /// <summary>What can be done with an item of the strip, for use with <see cref="Entry"/>.</summary>
    public const int Show = 0, Mode = 1, Left = 4, Right = 5, Rename = 6, Remove = 7, Limit = 10;
    /// <summary>The look that only this item has. The first number of each group gives it back the look of the whole strip.</summary>
    public const int OwnStyle = 20, OwnGraph = 30, OwnWidth = 40;

    private const int FirstEntry = 1000, PerEntry = 50;

    /// <param name="index">Place of the item on the strip.</param>
    public static int Entry(int index, int action) => FirstEntry + index * PerEntry + action;

    /// <summary>The place of the item and what to do with it. Null for a command that belongs to no item.</summary>
    public static (int Index, int Action)? OfEntry(int command) => command >= FirstEntry ? Math.DivRem(command - FirstEntry, PerEntry) : null;

    /// <summary>Choices that only change how the strip looks. The strip shows them as soon as they are highlighted.</summary>
    public static bool IsAppearance(int command) =>
        OfEntry(command) is { } entry ? entry.Action is >= Mode and < Left or >= OwnStyle : command is >= Style and < Language;

    /// <summary>Changes the settings. False when there is nothing to save.</summary>
    /// <param name="sensors">The sensors that the menu offered.</param>
    /// <param name="askName">Gets a sensor and a name to start with. Returns null when the user cancels.</param>
    /// <param name="outdated">The item whose graph has to start again.</param>
    public static bool Apply(AppSettings settings, int command, IReadOnlyList<SensorReading> sensors, Func<string, string, string?> askName, out string? outdated)
    {
        outdated = null;
        switch (command)
        {
            case Temperatures:
                settings.ShowTemperatures = !settings.ShowTemperatures;
                return true;
            case AdminTemperatures:
                settings.AdminTemperatures = !settings.AdminTemperatures;
                return true;
            case CheckForUpdates:
                settings.CheckForUpdates = !settings.CheckForUpdates;
                return true;
            case >= FirstEntry:
                var (index, action) = OfEntry(command)!.Value;
                return index < settings.Entries.Count && ApplyToEntry(settings, settings.Entries[index], action, askName, out outdated);
            case >= Add when command - Add < sensors.Count:
                string sensor = sensors[command - Add].Id;
                if (askName(sensor, SensorId.DefaultName(sensor)) is not { } name) return false;
                settings.Add(sensor, name);
                return true;
            case >= Placement and < Add when Choose<StripPlacement>(command - Placement, out var placement):
                settings.Placement = placement;
                return true;
            case >= Language and < Placement when Choose<Language>(command - Language, out var language):
                settings.Language = language;
                return true;
            case >= Width and < Language when Choose<StripWidth>(command - Width, out var width):
                settings.Width = width;
                return true;
            case >= Graph and < Width when Choose<GraphStyle>(command - Graph, out var graph):
                settings.Graph = graph;
                return true;
            case >= Theme and < Graph when Choose<ColorTheme>(command - Theme, out var theme):
                settings.Theme = theme;
                return true;
            case >= Style and < Theme when Choose<StripStyle>(command - Style, out var style):
                settings.Style = style;
                return true;
            case >= Refresh and < Style when command - Refresh < AppSettings.RefreshChoices.Length:
                settings.RefreshMs = AppSettings.RefreshChoices[command - Refresh];
                return true;
            default:
                return false;
        }
    }

    private static bool ApplyToEntry(AppSettings settings, StripEntry entry, int action, Func<string, string, string?> askName, out string? outdated)
    {
        outdated = null;
        switch (action)
        {
            case Show:
                settings.Update(entry with { Visible = !entry.Visible });
                return true;
            case Left or Right:
                settings.Move(entry.Id, action == Left ? -1 : 1);
                return true;
            case Rename when entry.Metric is null:
                if (askName(entry.Id, entry.Name) is not { } name) return false;
                settings.Update(entry with { Name = name });
                return true;
            case Remove when entry.Metric is null:
                settings.Remove(entry.Id);
                outdated = entry.Id;
                return true;
            case >= OwnWidth when ChooseOwn<StripWidth>(action - OwnWidth, out var width):
                settings.Update(entry with { Width = width });
                return true;
            case >= OwnGraph and < OwnWidth when ChooseOwn<GraphStyle>(action - OwnGraph, out var graph):
                settings.Update(entry with { Graph = graph });
                return true;
            case >= OwnStyle and < OwnGraph when ChooseOwn<StripStyle>(action - OwnStyle, out var style):
                settings.Update(entry with { Style = style });
                return true;
            case >= Limit and < OwnStyle when entry.Metric is null && action - Limit < StripEntry.LimitChoices.Length:
                settings.Update(entry with { Limit = StripEntry.LimitChoices[action - Limit] });
                outdated = entry.Id; // The old values were drawn for another limit.
                return true;
            case >= Mode and < Left when Choose<DisplayMode>(action - Mode, out var mode):
                settings.Update(entry with { Mode = mode });
                return true;
            default:
                return false;
        }
    }

    /// <summary>The first choice means the same as the whole strip, which is null.</summary>
    private static bool ChooseOwn<T>(int index, out T? choice) where T : struct, Enum
    {
        bool known = Choose<T>(Math.Max(0, index - 1), out var own);
        choice = index == 0 ? null : own;
        return known;
    }

    private static bool Choose<T>(int index, out T choice) where T : struct, Enum
    {
        var all = Enum.GetValues<T>();
        choice = index < all.Length ? all[index] : default;
        return index < all.Length;
    }
}
