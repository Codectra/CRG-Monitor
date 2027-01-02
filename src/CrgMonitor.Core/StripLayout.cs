namespace CrgMonitor.Core;

public enum StripStyle
{
    /// <summary>Label, load and temperature in one row, the graph below them.</summary>
    Line,
    /// <summary>Large load, the label and the temperature next to it, a thin bar below.</summary>
    Big,
    /// <summary>Text drawn over the graph.</summary>
    Overlay,
    /// <summary>Label turned sideways, then the graph and the values at the same height.</summary>
    Vertical,
    /// <summary>Numbers only, in narrow columns.</summary>
    Columns,
}

/// <summary>How much space the strip takes. In the same order as in the menu.</summary>
public enum StripWidth { Narrow, Normal, Wide }

public enum TextRole { Label, Percent, Temperature }

public enum TextAlign { Left, Center, Right }

public enum GraphKind { Solid, Backdrop, Bar }

/// <summary>Where a text goes. Its digits are centered vertically in the box. A vertical text reads from bottom to top.</summary>
public readonly record struct TextBox(TextRole Role, int FontSize, int X, int Y, int Width, int Height, TextAlign Align, bool Vertical = false);

public readonly record struct GraphBox(GraphKind Kind, int X, int Y, int Width, int Height);

/// <param name="Label">The name of the item, shortened if it does not fit.</param>
public sealed record StripItem(StripEntry Entry, string Label, int X, int Width, TextBox[] Texts, GraphBox? Graph);

public readonly record struct LineBox(int X, int Y, int Width, int Height);

/// <param name="Lines">They separate items that would be hard to tell apart.</param>
public sealed record StripPlan(StripItem[] Items, int Width, int Height, LineBox[] Lines);

/// <summary>
/// Decides where everything in the strip goes. Sizes in this file are pixels at 100 % scaling.
/// </summary>
public sealed class StripLayout
{
    /// <summary>The tallest style. The standard taskbar is 48 px high.</summary>
    public const int ContentHeight = 40;

    /// <summary>The narrowest taskbar at a side of the screen at 100 % scaling, a load of 100 % and a bit of space.</summary>
    public const int SideWidth = 40;

    private const double Padding = 8, Gap = 5, VerticalBody = 29, StackGap = 8, SideMargin = 4;

    /// <summary>
    /// What one metric shows. AnyTemperature keeps all metrics equally wide, even if RAM has no temperature.
    /// OnlyTemperature is for items that the user added: they have no load, so the temperature is the main number.
    /// TwoRows says that some item shows something above a temperature. The others then keep the same rows, even if one stays empty.
    /// The item may not be narrower than Least.
    /// </summary>
    private readonly record struct Content(int LabelFont, int LabelWidth, bool Percent, bool Temperature, bool Graph, bool AnyTemperature, bool OnlyTemperature, bool TwoRows, int Least)
    {
        public int AtLeast(int width) => Math.Max(width, Least);
        public TextRole MainRole => OnlyTemperature ? TextRole.Temperature : TextRole.Percent;
        public bool Main => OnlyTemperature ? Temperature : Percent;
        public bool SideTemperature => Temperature && !OnlyTemperature;
    }

    private readonly StripEntry[] _visible;
    private readonly bool _ramTemperature;
    private readonly double _scale;
    private readonly int _height;
    private readonly Func<string, int, int> _measure;
    private readonly StripWidth _width;
    private readonly StripPlacement _placement;
    /// <summary>No item may be narrower. In a stack all of them are as wide as the widest one.</summary>
    private readonly int _minimum;
    /// <summary>The width of a taskbar at a side of the screen, zero for any other.</summary>
    private readonly int _side;

    private StripLayout(StripEntry[] visible, bool ramTemperature, double scale, int height, Func<string, int, int> measure, StripWidth width, StripPlacement placement, int minimum, int side)
    {
        (_visible, _ramTemperature, _scale, _height, _measure, _width, _placement, _side) = (visible, ramTemperature, scale, height, measure, width, placement, side);
        _minimum = side > 0 ? Math.Max(1, side - 2 * Px(SideMargin)) : minimum;
    }

    private bool Stacked => _side > 0 || _placement == StripPlacement.Vertical;

    /// <summary>
    /// Lays the metrics out left to right. When they do not fit, the strip gets narrower, and at last it shows only numbers.
    /// A vertical strip has them below each other, all equally wide. So does one on a taskbar at a side of the screen,
    /// which has room only for numbers.
    /// </summary>
    /// <param name="ramTemperature">Whether this PC has memory modules with a readable sensor.</param>
    /// <param name="height">Of the taskbar. A floating strip is as high as it needs.</param>
    /// <param name="available">The largest width of a strip that is not vertical.</param>
    /// <param name="measure">Returns the width of a text at a font size, both in device pixels.</param>
    /// <param name="side">The width of a taskbar at a side of the screen, zero for any other.</param>
    public static StripPlan Build(AppSettings settings, bool ramTemperature, double scale, int height, int available, Func<string, int, int> measure, int side = 0)
    {
        var visible = settings.Entries.Where(entry => entry.Visible).ToArray();
        StripPlan Try(StripStyle style, StripWidth width, int minimum = 0) =>
            new StripLayout(visible, ramTemperature, scale, height, measure, width, settings.Placement, minimum, side).Build(settings, style);
        if (side > 0) return Try(StripStyle.Columns, StripWidth.Narrow);
        if (settings.Placement == StripPlacement.Vertical)
        {
            int widest = Try(settings.Style, settings.Width).Items.Select(item => item.Width).DefaultIfEmpty().Max();
            return Try(settings.Style, settings.Width, widest);
        }
        for (var width = settings.Width; width >= StripWidth.Narrow; width--)
        {
            var plan = Try(settings.Style, width);
            if (plan.Width <= available) return plan;
        }
        return Try(StripStyle.Columns, StripWidth.Narrow);
    }

    private StripPlan Build(AppSettings settings, StripStyle style)
    {
        var items = new List<StripItem>(_visible.Length);
        bool anyTemperature = settings.ShowTemperatures && (_ramTemperature || _visible.Any(entry => entry.Metric is MetricKind.Cpu or MetricKind.Gpu));
        bool HasNumber(StripEntry entry) => style == StripStyle.Columns || entry.Mode != DisplayMode.Graph;
        bool HasTemperature(StripEntry entry) => entry.Metric is null ? HasNumber(entry) : settings.ShowTemperatures && (entry.Metric != MetricKind.Ram || _ramTemperature);
        // Large numbers have the name above the temperature, the other looks have the load there.
        bool twoRows = _visible.Any(entry => entry.Metric is not null && (style == StripStyle.Big || HasNumber(entry)) && HasTemperature(entry));
        bool anyMetric = _visible.Any(entry => entry.Metric is not null);
        var heights = new List<int>(_visible.Length);
        int padding = Px(Padding), x = padding, y = padding;
        foreach (var entry in _visible)
        {
            bool added = entry.Metric is null;
            int labelFont = Px(style is StripStyle.Line or StripStyle.Big ? 10 : 9);
            string label = style == StripStyle.Vertical ? Shorten(entry.Label, labelFont, Px(VerticalBody)) : _side > 0 ? Shorten(entry.Label, labelFont, _minimum) : entry.Label;
            var content = new Content(
                labelFont,
                added ? _measure(label, labelFont) : MetricLabelWidth(labelFont),
                Percent: HasNumber(entry) && !added,
                Temperature: HasTemperature(entry),
                Graph: style != StripStyle.Columns && entry.Mode != DisplayMode.Number,
                anyTemperature && !added,
                OnlyTemperature: added,
                twoRows,
                _minimum);
            // An added item is as wide as a built-in metric, so that everything in it is at the same place. Only a long name makes it wider.
            if (added && anyMetric)
            {
                var metric = content with { LabelWidth = MetricLabelWidth(labelFont), Percent = content.Temperature, AnyTemperature = anyTemperature, OnlyTemperature = false };
                content = content with { Least = Arrange(style, metric, []).Width };
            }
            var texts = new List<TextBox>(3);
            var (width, height, graph) = Arrange(style, content, texts);
            if (items.Count > 0)
            {
                if (Stacked) y += Px(StackGap);
                else x += style == StripStyle.Columns ? Px(8, 12, 18) : Px(9, 15, 20);
            }
            int left = _side > 0 ? Math.Max(0, (_side - width) / 2) : x;
            items.Add(Move(new(entry, label, 0, width, texts.ToArray(), graph), left, Stacked ? y : 0));
            heights.Add(height);
            if (Stacked) y += height;
            else x += width;
        }
        if (_side > 0) return new(items.ToArray(), items.Select(item => item.Width).Append(_side).Max(), y + padding, []);
        if (Stacked) return new(items.ToArray(), x + _minimum + padding, y + padding, []);
        int total = _placement.IsOnTaskbar() ? _height : heights.DefaultIfEmpty().Max() + 2 * padding;
        // Without a line the numbers of an item could belong to the next name as well.
        LineBox[] lines = style == StripStyle.Vertical ? items.Zip(items.Skip(1), (item, next) => Between(item.X + item.Width, next.X, total)).ToArray() : [];
        return new(items.Select((item, index) => Move(item, 0, Math.Max(0, (total - heights[index]) / 2))).ToArray(), x + padding, total, lines);
    }

    private LineBox Between(int left, int right, int total)
    {
        int width = Px(1), height = Px(VerticalBody);
        return new(left + (right - left - width) / 2, Math.Max(0, (total - height) / 2), width, height);
    }

    private static StripItem Move(StripItem item, int x, int y) => item with
    {
        X = item.X + x,
        Texts = item.Texts.Select(text => text with { X = text.X + x, Y = text.Y + y }).ToArray(),
        Graph = item.Graph is { } graph ? graph with { X = graph.X + x, Y = graph.Y + y } : null,
    };

    // The looks below start at zero and return their size. Build then puts them to their place.

    private (int Width, int Height, GraphBox? Graph) Arrange(StripStyle style, Content show, List<TextBox> texts) => style switch
    {
        StripStyle.Line when _width == StripWidth.Narrow => NarrowLine(show, texts),
        StripStyle.Line => Line(show, texts),
        StripStyle.Big => Big(show, texts),
        StripStyle.Overlay => Overlay(show, texts),
        StripStyle.Vertical => Vertical(show, texts),
        _ => Columns(show, texts),
    };

    private (int Width, int Height, GraphBox? Graph) Line(Content show, List<TextBox> texts)
    {
        int font = Px(12);
        int label = show.LabelWidth, percent = PercentWidth(font), temperature = TemperatureWidth(font), gap = Px(Gap);
        int row = Px(11), space = Px(4), graph = Px(20);
        int width = show.AtLeast(label + gap + (show.OnlyTemperature ? temperature : percent) + (show.AnyTemperature ? gap + temperature : 0) + WiderGraph(show));
        texts.Add(new(TextRole.Label, show.LabelFont, 0, 0, label, row, TextAlign.Left));
        int right = width;
        if (show.Temperature) texts.Add(new(TextRole.Temperature, font, right - temperature, 0, temperature, row, TextAlign.Right));
        // The place of a missing temperature stays empty, so that all loads are at the same place.
        if (show.Temperature || show.AnyTemperature) right -= temperature + gap;
        if (show.Percent) texts.Add(new(TextRole.Percent, font, right - percent, 0, percent, row, TextAlign.Right));
        else if (!show.Temperature) texts[0] = texts[0] with { Width = width };
        return show.Graph ? (width, row + space + graph, new(GraphKind.Solid, 0, row + space, width, graph)) : (width, row, null);
    }

    /// <summary>The text above the graph decides how wide an item is. So temperatures move down next to the graph when there are loads too.</summary>
    private (int Width, int Height, GraphBox? Graph) NarrowLine(Content show, List<TextBox> texts)
    {
        int font = Px(12), gap = Px(Gap), percent = PercentWidth(font), temperature = TemperatureWidth(font);
        int row = Px(11), lowerTop = row + Px(4), graphHeight = Px(20);
        texts.Add(new(TextRole.Label, show.LabelFont, 0, 0, show.LabelWidth, row, TextAlign.Left));
        if (!show.TwoRows)
        {
            int main = MainWidth(show, font), whole = show.AtLeast(show.LabelWidth + gap + main);
            if (show.Main) texts.Add(new(show.MainRole, font, whole - main, 0, main, row, TextAlign.Right));
            else if (show.SideTemperature) texts.Add(new(TextRole.Temperature, font, whole - temperature, 0, temperature, row, TextAlign.Right));
            return show.Graph ? (whole, lowerTop + graphHeight, new(GraphKind.Solid, 0, lowerTop, whole, graphHeight)) : (whole, row, null);
        }

        // All graphs are as wide as what a temperature leaves of a built-in metric.
        int upperWidth = show.LabelWidth + (show.OnlyTemperature ? 0 : gap + percent), graph = MetricLabelWidth(show.LabelFont) + percent - temperature;
        int width = show.AtLeast(Math.Max(upperWidth, (show.Graph ? graph + gap : 0) + temperature));
        if (Stacked) graph = width - temperature - gap;
        // Items next to each other have common rows, also those that leave one empty.
        bool anyGraph = show.Graph || !Stacked && _visible.Any(entry => entry.Mode != DisplayMode.Number);
        int lower = anyGraph ? graphHeight : show.Temperature || !Stacked ? row : 0;
        if (show.Percent) texts.Add(new(TextRole.Percent, font, width - percent, 0, percent, row, TextAlign.Right));
        if (show.Temperature) texts.Add(new(TextRole.Temperature, font, show.Graph ? graph + gap : width - temperature, lowerTop, temperature, lower, TextAlign.Right));
        return (width, lower > 0 ? lowerTop + lower : row, show.Graph ? new(GraphKind.Solid, 0, lowerTop, graph, lower) : null);
    }

    private (int Width, int Height, GraphBox? Graph) Big(Content show, List<TextBox> texts)
    {
        int bigFont = Px(17, 20, 20), font = Px(11);
        int number = PercentWidth(bigFont), side = show.LabelWidth, sideX = show.Main ? number + Px(Gap) : 0;
        if (show.AnyTemperature) side = Math.Max(side, TemperatureWidth(font));
        int main = Px(20), sideRow = Px(9), space = Px(6), bar = Px(3);
        int width = show.AtLeast(Math.Max(sideX + side, Px(40)));
        if (show.Main) texts.Add(new(show.MainRole, bigFont, 0, 0, number, main, TextAlign.Right));
        texts.Add(new(TextRole.Label, show.LabelFont, sideX, 0, side, show.TwoRows ? sideRow : main, TextAlign.Left));
        if (show.SideTemperature) texts.Add(new(TextRole.Temperature, font, sideX, main - sideRow, side, sideRow, TextAlign.Left));
        return show.Graph ? (width, main + space + bar, new(GraphKind.Bar, 0, main + space, width, bar)) : (width, main, null);
    }

    private (int Width, int Height, GraphBox? Graph) Overlay(Content show, List<TextBox> texts)
    {
        int font = Px(10), bigFont = Px(17);
        int label = show.LabelWidth, temperature = TemperatureWidth(font), number = MainWidth(show, bigFont);
        int edge = Px(4, 5, 5), tile = Px(ContentHeight), firstRow = Px(8);
        int width = show.AtLeast(Math.Max(Px(50, 72, 72), 2 * edge + Math.Max(label + Px(Gap) + temperature, number)) + WiderGraph(show));
        texts.Add(new(TextRole.Label, show.LabelFont, edge, edge, label, firstRow, TextAlign.Left));
        if (show.SideTemperature) texts.Add(new(TextRole.Temperature, font, width - edge - temperature, edge, temperature, firstRow, TextAlign.Right));
        if (show.Main) texts.Add(new(show.MainRole, bigFont, edge, Px(18), number, Px(17), TextAlign.Left));
        return (width, tile, show.Graph ? new(GraphKind.Backdrop, 0, 0, width, tile) : null);
    }

    private (int Width, int Height, GraphBox? Graph) Vertical(Content show, List<TextBox> texts)
    {
        int font = Px(13), gap = Px(Gap), body = Px(VerticalBody);
        int label = Px(9), width = label;
        texts.Add(new(TextRole.Label, show.LabelFont, 0, 0, label, body, TextAlign.Center, Vertical: true));
        int graph = Px(22, 43, 43) + WiderGraph(show), values = Math.Max(PercentWidth(font), TemperatureWidth(font));
        if (show.Graph) width += gap + graph;
        if (show.Percent || show.Temperature) width += gap + values;
        width = show.AtLeast(width);
        // At the right edge, so that the numbers of a stack are in one column even if an item has no graph.
        AddValues(show, texts, show.TwoRows, font, font, width - values, 0, values, body, TextAlign.Left);
        return (width, body, show.Graph ? new(GraphKind.Solid, label + gap, 0, graph, body) : null);
    }

    private (int Width, int Height, GraphBox? Graph) Columns(Content show, List<TextBox> texts)
    {
        int font = Px(12), smallFont = Px(11);
        int width = Math.Max(show.LabelWidth, MainWidth(show, font));
        if (show.Temperature) width = Math.Max(width, TemperatureWidth(smallFont));
        width = show.AtLeast(width);
        int label = Px(8), space = Px(4), values = Px(24);
        bool twoRows = show.TwoRows;
        // Items below each other have no common rows, an empty one would only be a hole.
        if (Stacked && !(show.Percent && show.Temperature)) (twoRows, values) = (false, values / 2);
        texts.Add(new(TextRole.Label, show.LabelFont, 0, 0, width, label, TextAlign.Center));
        AddValues(show, texts, twoRows, font, smallFont, 0, label + space, width, values, TextAlign.Center);
        return (width, label + space + values, null);
    }

    /// <summary>The load above the temperature, or the only one of them centered when no item has both.</summary>
    private static void AddValues(Content show, List<TextBox> texts, bool twoRows, int percentFont, int temperatureFont, int x, int y, int width, int height, TextAlign align)
    {
        int row = twoRows ? height / 2 : height;
        if (show.Percent) texts.Add(new(TextRole.Percent, percentFont, x, y, width, row, align));
        if (show.Temperature) texts.Add(new(TextRole.Temperature, temperatureFont, x, y + height - row, width, row, align));
    }

    private int Px(double size) => Math.Max(1, (int)Math.Round(size * _scale));

    private int Px(double narrow, double normal, double wide) => Px(_width switch { StripWidth.Narrow => narrow, StripWidth.Wide => wide, _ => normal });

    private int WiderGraph(Content show) => _width == StripWidth.Wide && show.Graph ? Px(35) : 0;

    /// <summary>The built-in metrics are equally wide. An added one is as wide as its own name needs.</summary>
    private int MetricLabelWidth(int font) => _visible.Where(entry => entry.Metric is not null).Max(entry => _measure(entry.Label, font));

    private string Shorten(string text, int font, int width)
    {
        if (_measure(text, font) <= width) return text;
        int length = text.Length - 1;
        while (length > 1 && _measure(text[..length] + "…", font) > width) length--;
        return text[..length] + "…";
    }

    private int MainWidth(Content show, int font) => show.OnlyTemperature ? TemperatureWidth(font) : PercentWidth(font);

    private int PercentWidth(int font) => _measure("100%", font);

    private int TemperatureWidth(int font) => _measure("100°", font);
}
