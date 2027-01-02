using System.Globalization;
using System.Text;

namespace CrgMonitor.Core;

/// <summary>User settings, stored as simple "key=value" lines. Anything unreadable falls back to its default.</summary>
public sealed class AppSettings
{
    public static readonly int[] RefreshChoices = [500, 1000, 2000, 5000, 10_000];

    public bool ShowTemperatures { get; set; } = true;
    public int RefreshMs { get; set; } = 1000;
    public bool FirstRunDone { get; set; }
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>A portable copy starts a program with administrator rights for the temperatures of the CPU, RAM and motherboard.</summary>
    public bool AdminTemperatures { get; set; }
    /// <summary>The strip has already got its first disk, or there was none. A disk that the user removed must not come back.</summary>
    public bool DiskOffered { get; set; }
    public StripStyle Style { get; set; } = StripStyle.Line;
    public Language Language { get; set; } = Language.English;
    public ColorTheme Theme { get; set; } = ColorTheme.Aurora;
    public GraphStyle Graph { get; set; } = GraphStyle.AreaLine;
    public StripWidth Width { get; set; } = StripWidth.Normal;
    public StripPlacement Placement { get; set; } = StripPlacement.TaskbarEnd;
    /// <summary>Where the strip floats. Kept also while it is on the taskbar.</summary>
    public FloatingSpot Spot { get; set; } = FloatingSpot.Default;
    public const int MaxAdded = 8;

    private readonly List<StripEntry> _entries = Enum.GetValues<MetricKind>().Select(StripEntry.For).ToList();

    /// <summary>Items of the strip from left to right. The built-in ones are always there, possibly hidden.</summary>
    public IReadOnlyList<StripEntry> Entries => _entries;

    public bool CanAdd => _entries.Count(entry => entry.Metric is null) < MaxAdded;

    public StripEntry? Find(string id) => _entries.Find(entry => entry.Id == id);

    /// <summary>Puts a temperature at the right end of the strip.</summary>
    public void Add(string sensor, string name)
    {
        if (!CanAdd || !SensorId.IsKnown(sensor) || Find(sensor) is not null) return;
        int color = Enumerable.Range(0, StripColors.AccentCount).MinBy(c => _entries.Count(entry => StripColors.AccentOf(entry) == c));
        _entries.Add(new(sensor, Limit: SensorId.DefaultLimit(sensor), Color: color, Name: NameOrDefault(sensor, name)));
    }

    /// <summary>At the very first start puts a disk next to the built-in metrics. True when there is something to save.</summary>
    /// <param name="sensors">What can be read, with the most important disk before the others.</param>
    public bool OfferDisk(IReadOnlyList<SensorReading> sensors)
    {
        if (DiskOffered) return false;
        DiskOffered = true;
        if (!_entries.Exists(entry => SensorId.IsDisk(entry.Id)) && sensors.FirstOrDefault(sensor => SensorId.IsDisk(sensor.Id)).Id is { } disk) Add(disk, "");
        return true;
    }

    /// <summary>Removes an added temperature. A built-in metric can only be hidden.</summary>
    public void Remove(string id) => _entries.RemoveAll(entry => entry.Id == id && entry.Metric is null);

    /// <summary>Replaces the item with the same id.</summary>
    public void Update(StripEntry changed)
    {
        int index = _entries.FindIndex(entry => entry.Id == changed.Id);
        if (index >= 0) _entries[index] = changed with { Name = changed.Metric is null ? NameOrDefault(changed.Id, changed.Name) : "" };
    }

    public bool CanMove(string id, int step) => Neighbor(id, step) >= 0;

    /// <summary>Swaps an item with the nearest visible one to the left (-1) or to the right (1).</summary>
    public void Move(string id, int step)
    {
        int from = _entries.FindIndex(entry => entry.Id == id), to = Neighbor(id, step);
        if (to >= 0) (_entries[from], _entries[to]) = (_entries[to], _entries[from]);
    }

    /// <summary>Takes an item from one place and puts it to another. The items between them shift by one.</summary>
    public void MoveTo(int from, int to)
    {
        if (from < 0 || from >= _entries.Count || to < 0 || to >= _entries.Count) return;
        var entry = _entries[from];
        _entries.RemoveAt(from);
        _entries.Insert(to, entry);
    }

    private int Neighbor(string id, int step)
    {
        for (int i = _entries.FindIndex(entry => entry.Id == id) + step; i >= 0 && i < _entries.Count; i += step)
            if (_entries[i].Visible) return i;
        return -1;
    }

    private static string NameOrDefault(string sensor, string name) =>
        StripEntry.CleanName(name) is { Length: > 0 } clean ? clean : SensorId.DefaultName(sensor);

    public static AppSettings Parse(string text)
    {
        var settings = new AppSettings();
        settings._entries.Clear();
        foreach (var line in text.Split('\n'))
        {
            int separator = line.IndexOf('=');
            if (separator <= 0) continue;
            string value = line[(separator + 1)..].Trim();
            switch (line[..separator].Trim())
            {
                case "item": settings.ReadEntry(value); break;
                case "itemlook": settings.ReadLook(value); break;
                case "style": settings.Style = ParseName(value, settings.Style, Name); break;
                case "language": settings.Language = ParseName(value, settings.Language, Name); break;
                case "colors": settings.Theme = ParseName(value, settings.Theme, Name); break;
                case "graph": settings.Graph = ParseName(value, settings.Graph, Name); break;
                case "width": settings.Width = ParseName(value, settings.Width, Name); break;
                case "place": settings.Placement = ParseName(value, settings.Placement, Name); break;
                case "position": settings.Spot = ParseSpot(value) ?? settings.Spot; break;
                case "temperatures": settings.ShowTemperatures = ParseBool(value, settings.ShowTemperatures); break;
                case "admintemperatures": settings.AdminTemperatures = ParseBool(value, settings.AdminTemperatures); break;
                case "updates": settings.CheckForUpdates = ParseBool(value, settings.CheckForUpdates); break;
                case "diskoffered": settings.DiskOffered = ParseBool(value, settings.DiskOffered); break;
                case "firstrundone": settings.FirstRunDone = ParseBool(value, settings.FirstRunDone); break;
                case "refresh":
                    if (Array.Find(RefreshChoices, ms => ValueText.Seconds(ms) == value) is > 0 and var refresh) settings.RefreshMs = refresh;
                    break;
            }
        }
        foreach (var kind in Enum.GetValues<MetricKind>())
            if (settings.Find(StripEntry.For(kind).Id) is null) settings._entries.Add(StripEntry.For(kind));
        return settings;
    }

    public string Serialize() => new StringBuilder()
        .AppendJoin("", _entries.Select(Format))
        .Append("style=").Append(Name(Style)).Append('\n')
        .Append("language=").Append(Name(Language)).Append('\n')
        .Append("colors=").Append(Name(Theme)).Append('\n')
        .Append("graph=").Append(Name(Graph)).Append('\n')
        .Append("width=").Append(Name(Width)).Append('\n')
        .Append("place=").Append(Name(Placement)).Append('\n')
        .Append("position=").Append(Format(Spot)).Append('\n')
        .Append("temperatures=").Append(Format(ShowTemperatures)).Append('\n')
        .Append("admintemperatures=").Append(Format(AdminTemperatures)).Append('\n')
        .Append("refresh=").Append(ValueText.Seconds(RefreshMs)).Append('\n')
        .Append("updates=").Append(Format(CheckForUpdates)).Append('\n')
        .Append("diskoffered=").Append(Format(DiskOffered)).Append('\n')
        .Append("firstrundone=").Append(Format(FirstRunDone)).Append('\n')
        .ToString();

    private static string Name(StripStyle style) => style switch
    {
        StripStyle.Big => "big",
        StripStyle.Overlay => "overlay",
        StripStyle.Vertical => "vertical",
        StripStyle.Columns => "columns",
        _ => "line",
    };

    /// <summary>The code that the settings and the installer use.</summary>
    public static string Name(Language language) => language switch
    {
        Language.Slovak => "sk",
        Language.Czech => "cs",
        Language.Polish => "pl",
        Language.Hungarian => "hu",
        Language.German => "de",
        Language.Ukrainian => "uk",
        Language.Spanish => "es",
        Language.French => "fr",
        Language.Italian => "it",
        Language.Portuguese => "pt",
        Language.Russian => "ru",
        Language.Chinese => "zh",
        Language.Japanese => "ja",
        _ => "en",
    };

    private static string Name(ColorTheme theme) => theme switch
    {
        ColorTheme.Original => "original",
        ColorTheme.Neon => "neon",
        ColorTheme.Sunset => "sunset",
        ColorTheme.Ice => "ice",
        _ => "aurora",
    };

    private static string Name(GraphStyle graph) => graph switch
    {
        GraphStyle.Area => "area",
        GraphStyle.Line => "line",
        GraphStyle.Bars => "bars",
        GraphStyle.Blocks => "blocks",
        _ => "arealine",
    };

    private static string Name(StripWidth width) => width switch
    {
        StripWidth.Narrow => "narrow",
        StripWidth.Wide => "wide",
        _ => "normal",
    };

    private static string Name(StripPlacement placement) => placement switch
    {
        StripPlacement.Horizontal => "horizontal",
        StripPlacement.Vertical => "vertical",
        StripPlacement.TaskbarStart => "taskbarstart",
        StripPlacement.TaskbarCenter => "taskbarcenter",
        _ => "taskbar", // Version 1.1.0 knew only this place on the taskbar.
    };

    // The name of the screen is the last part, because it may contain anything.
    private static string Format(FloatingSpot spot) =>
        $"{(spot.Horizontal.Far ? "right" : "left")};{ValueText.Number(spot.Horizontal.Distance)};{(spot.Vertical.Far ? "bottom" : "top")};{ValueText.Number(spot.Vertical.Distance)};{spot.Screen}";

    private static FloatingSpot? ParseSpot(string value)
    {
        var parts = value.Split(';', 5);
        return parts.Length == 5 && ParseEdge(parts[0], parts[1], "left", "right") is { } horizontal && ParseEdge(parts[2], parts[3], "top", "bottom") is { } vertical
            ? new(parts[4], horizontal, vertical)
            : null;
    }

    private static ScreenEdge? ParseEdge(string edge, string distance, string near, string far) =>
        (edge == near || edge == far) && ParseNumber(distance) is >= 0 and <= ScreenEdge.MaxDistance and var number ? new(edge == far, number) : null;

    private static T ParseName<T>(string value, T fallback, Func<T, string> name) where T : struct, Enum => ParseName(value, name) ?? fallback;

    private static T? ParseName<T>(string? value, Func<T, string> name) where T : struct, Enum
    {
        foreach (var choice in Enum.GetValues<T>())
            if (name(choice) == value) return choice;
        return null;
    }

    private static string Format(bool value) => value ? "on" : "off";

    // The name is the last part, because it may contain anything.
    private static string Format(StripEntry entry)
    {
        string mode = entry.Mode switch
        {
            DisplayMode.Number => "number",
            DisplayMode.Graph => "graph",
            _ => "both",
        };
        string line = $"item={entry.Id};{Format(entry.Visible)};{mode}";
        if (entry.Metric is null) line += $";{ValueText.Number(entry.Limit)};{ValueText.Number(entry.Color)};{entry.Name}";
        // In a line of its own, because older versions take everything that follows the color for the name.
        if (entry.Style is not null || entry.Graph is not null || entry.Width is not null)
            line += $"\nitemlook={entry.Id};{(entry.Style is { } style ? Name(style) : "")};{(entry.Graph is { } graph ? Name(graph) : "")};{(entry.Width is { } width ? Name(width) : "")}";
        return line + "\n";
    }

    private static bool ParseBool(string? value, bool fallback) => value switch
    {
        "on" => true,
        "off" => false,
        _ => fallback,
    };

    /// <summary>The line follows the one with the item. What is empty or unknown is the same as on the whole strip.</summary>
    private void ReadLook(string value)
    {
        var parts = value.Split(';');
        if (Find(parts[0]) is not { } entry) return;
        Update(entry with
        {
            Style = ParseName<StripStyle>(parts.ElementAtOrDefault(1), Name),
            Graph = ParseName<GraphStyle>(parts.ElementAtOrDefault(2), Name),
            Width = ParseName<StripWidth>(parts.ElementAtOrDefault(3), Name),
        });
    }

    private void ReadEntry(string value)
    {
        var parts = value.Split(';', 6);
        string id = parts[0];
        var entry = new StripEntry(id);
        bool added = entry.Metric is null;
        if (Find(id) is not null || added && (!CanAdd || !SensorId.IsKnown(id))) return;

        entry = entry with
        {
            Visible = ParseBool(parts.ElementAtOrDefault(1), true),
            Mode = parts.ElementAtOrDefault(2) switch
            {
                "number" => DisplayMode.Number,
                "graph" => DisplayMode.Graph,
                _ => DisplayMode.Both,
            },
        };
        if (added)
        {
            int limit = ParseNumber(parts.ElementAtOrDefault(3)), color = ParseNumber(parts.ElementAtOrDefault(4));
            entry = entry with
            {
                Limit = StripEntry.LimitChoices.Contains(limit) ? limit : SensorId.DefaultLimit(id),
                Color = color >= 0 && color < StripColors.AccentCount ? color : 0,
                Name = NameOrDefault(id, parts.ElementAtOrDefault(5) ?? ""),
            };
        }
        _entries.Add(entry);
    }

    private static int ParseNumber(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : -1;
}
