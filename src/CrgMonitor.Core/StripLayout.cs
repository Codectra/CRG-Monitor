namespace CrgMonitor.Core;

public enum StripStyle
{
    /// <summary>Label, load and temperature in one row, the graph below them.</summary>
    Line,
    /// <summary>Large load, the label and the temperature next to it, a thin bar below.</summary>
    Big,
    /// <summary>Text drawn over the graph.</summary>
    Overlay,
    /// <summary>Label turned sideways, then the values and the graph at the same height.</summary>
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

public sealed record StripPlan(StripItem[] Items, int Width);

/// <summary>
/// Decides where everything in the strip goes. Sizes in this file are pixels at 100 % scaling.
/// </summary>
public sealed class StripLayout
{
    /// <summary>The tallest style. The standard taskbar is 48 px high.</summary>
    public const int ContentHeight = 40;

    private const double Padding = 8, Gap = 5, VerticalBody = 29;

    /// <summary>
    /// What one metric shows. AnyTemperature keeps all metrics equally wide, even if RAM has no temperature.
    /// OnlyTemperature is for items that the user added: they have no load, so the temperature is the main number.
    /// </summary>
    private readonly record struct Content(int LabelFont, int LabelWidth, bool Percent, bool Temperature, bool Graph, bool AnyTemperature, bool OnlyTemperature)
    {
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

    private StripLayout(StripEntry[] visible, bool ramTemperature, double scale, int height, Func<string, int, int> measure, StripWidth width) =>
        (_visible, _ramTemperature, _scale, _height, _measure, _width) = (visible, ramTemperature, scale, height, measure, width);

    /// <summary>Lays the metrics out left to right. When they do not fit, the strip gets narrower, and at last it shows only numbers.</summary>
    /// <param name="ramTemperature">Whether this PC has memory modules with a readable sensor.</param>
    /// <param name="measure">Returns the width of a text at a font size, both in device pixels.</param>
    public static StripPlan Build(AppSettings settings, bool ramTemperature, double scale, int height, int available, Func<string, int, int> measure)
    {
        var visible = settings.Entries.Where(entry => entry.Visible).ToArray();
        StripPlan Try(StripStyle style, StripWidth width) => new StripLayout(visible, ramTemperature, scale, height, measure, width).Build(settings, style);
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
        int x = Px(Padding);
        foreach (var entry in _visible)
        {
            bool added = entry.Metric is null, number = style == StripStyle.Columns || entry.Mode != DisplayMode.Graph;
            int labelFont = Px(style is StripStyle.Line or StripStyle.Big ? 10 : 9);
            string label = style == StripStyle.Vertical ? Shorten(entry.Label, labelFont, Px(VerticalBody)) : entry.Label;
            var content = new Content(
                labelFont,
                added ? _measure(label, labelFont) : MetricLabelWidth(labelFont),
                Percent: number && !added,
                Temperature: added ? number : settings.ShowTemperatures && (entry.Metric != MetricKind.Ram || _ramTemperature),
                Graph: style != StripStyle.Columns && entry.Mode != DisplayMode.Number,
                anyTemperature && !added,
                OnlyTemperature: added);
            var texts = new List<TextBox>(3);
            var (width, graph) = style switch
            {
                StripStyle.Line when _width == StripWidth.Narrow => NarrowLine(content, texts),
                StripStyle.Line => Line(content, texts),
                StripStyle.Big => Big(content, texts),
                StripStyle.Overlay => Overlay(content, texts),
                StripStyle.Vertical => Vertical(content, texts),
                _ => Columns(content, texts),
            };
            if (items.Count > 0) x += style == StripStyle.Columns ? Px(8, 12, 18) : Px(9, 15, 20);
            items.Add(new(entry, label, x, width,
                texts.Select(t => t with { X = t.X + x }).ToArray(),
                graph is { } g ? g with { X = g.X + x } : null));
            x += width;
        }
        return new(items.ToArray(), x + Px(Padding));
    }

    private (int Width, GraphBox? Graph) Line(Content show, List<TextBox> texts)
    {
        int font = Px(12);
        int label = show.LabelWidth, percent = PercentWidth(font), temperature = TemperatureWidth(font), gap = Px(Gap);
        int row = Px(11), space = Px(4), graph = Px(20);
        int width = label + gap + (show.OnlyTemperature ? temperature : percent) + (show.AnyTemperature ? gap + temperature : 0) + WiderGraph(show);
        int top = Top(show.Graph ? row + space + graph : row);
        texts.Add(new(TextRole.Label, show.LabelFont, 0, top, label, row, TextAlign.Left));
        int right = width;
        if (show.Temperature)
        {
            texts.Add(new(TextRole.Temperature, font, right - temperature, top, temperature, row, TextAlign.Right));
            right -= temperature + gap;
        }
        if (show.Percent) texts.Add(new(TextRole.Percent, font, right - percent, top, percent, row, TextAlign.Right));
        else if (!show.Temperature) texts[0] = texts[0] with { Width = width };
        return (width, show.Graph ? new(GraphKind.Solid, 0, top + row + space, width, graph) : null);
    }

    /// <summary>The text above the graph decides how wide an item is. So the temperature moves down next to the graph.</summary>
    private (int Width, GraphBox? Graph) NarrowLine(Content show, List<TextBox> texts)
    {
        int font = Px(12), gap = Px(Gap), main = MainWidth(show, font), temperature = TemperatureWidth(font);
        int width = show.LabelWidth + gap + main;
        bool moved = show.Main && show.SideTemperature;
        int row = Px(11), space = Px(4), lower = show.Graph ? Px(20) : moved ? row : 0;
        int top = Top(lower > 0 ? row + space + lower : row), lowerTop = top + row + space;
        texts.Add(new(TextRole.Label, show.LabelFont, 0, top, show.LabelWidth, row, TextAlign.Left));
        if (show.Main) texts.Add(new(show.MainRole, font, width - main, top, main, row, TextAlign.Right));
        if (moved) texts.Add(new(TextRole.Temperature, font, width - temperature, lowerTop, temperature, lower, TextAlign.Right));
        else if (show.SideTemperature) texts.Add(new(TextRole.Temperature, font, width - temperature, top, temperature, row, TextAlign.Right));
        return (width, show.Graph ? new(GraphKind.Solid, 0, lowerTop, moved ? width - temperature - gap : width, lower) : null);
    }

    private (int Width, GraphBox? Graph) Big(Content show, List<TextBox> texts)
    {
        int bigFont = Px(17, 20, 20), font = Px(11);
        int number = MainWidth(show, bigFont), side = show.LabelWidth, sideX = show.Main ? number + Px(Gap) : 0;
        if (show.AnyTemperature) side = Math.Max(side, TemperatureWidth(font));
        int main = Px(20), sideRow = Px(9), space = Px(6), bar = Px(3);
        int width = Math.Max(sideX + side, Px(40));
        int top = Top(show.Graph ? main + space + bar : main);
        if (show.Main) texts.Add(new(show.MainRole, bigFont, 0, top, number, main, TextAlign.Right));
        texts.Add(new(TextRole.Label, show.LabelFont, sideX, top, side, show.SideTemperature ? sideRow : main, TextAlign.Left));
        if (show.SideTemperature) texts.Add(new(TextRole.Temperature, font, sideX, top + main - sideRow, side, sideRow, TextAlign.Left));
        return (width, show.Graph ? new(GraphKind.Bar, 0, top + main + space, width, bar) : null);
    }

    private (int Width, GraphBox? Graph) Overlay(Content show, List<TextBox> texts)
    {
        int font = Px(10), bigFont = Px(17);
        int label = show.LabelWidth, temperature = TemperatureWidth(font), number = MainWidth(show, bigFont);
        int edge = Px(4, 5, 5), tile = Px(ContentHeight), firstRow = Px(8), top = Top(tile);
        int width = Math.Max(Px(50, 72, 72), 2 * edge + Math.Max(label + Px(Gap) + temperature, number)) + WiderGraph(show);
        texts.Add(new(TextRole.Label, show.LabelFont, edge, top + edge, label, firstRow, TextAlign.Left));
        if (show.SideTemperature) texts.Add(new(TextRole.Temperature, font, width - edge - temperature, top + edge, temperature, firstRow, TextAlign.Right));
        if (show.Main) texts.Add(new(show.MainRole, bigFont, edge, top + Px(18), number, Px(17), TextAlign.Left));
        return (width, show.Graph ? new(GraphKind.Backdrop, 0, top, width, tile) : null);
    }

    private (int Width, GraphBox? Graph) Vertical(Content show, List<TextBox> texts)
    {
        int font = Px(13), gap = Px(Gap), body = Px(VerticalBody), top = Top(body);
        int width = Px(9);
        texts.Add(new(TextRole.Label, show.LabelFont, 0, top, width, body, TextAlign.Center, Vertical: true));
        if (show.Percent || show.Temperature)
        {
            int values = Math.Max(PercentWidth(font), TemperatureWidth(font));
            AddValues(show, texts, font, font, width + gap, top, values, body, TextAlign.Left);
            width += gap + values;
        }
        if (!show.Graph) return (width, null);
        int graph = Px(22, 43, 43) + WiderGraph(show);
        return (width + gap + graph, new(GraphKind.Solid, width + gap, top, graph, body));
    }

    private (int Width, GraphBox? Graph) Columns(Content show, List<TextBox> texts)
    {
        int font = Px(12), smallFont = Px(11);
        int width = Math.Max(show.LabelWidth, MainWidth(show, font));
        if (show.Temperature) width = Math.Max(width, TemperatureWidth(smallFont));
        int label = Px(8), space = Px(4), values = Px(24), top = Top(label + space + values);
        texts.Add(new(TextRole.Label, show.LabelFont, 0, top, width, label, TextAlign.Center));
        AddValues(show, texts, font, smallFont, 0, top + label + space, width, values, TextAlign.Center);
        return (width, null);
    }

    /// <summary>The load above the temperature, or the only one of them centered.</summary>
    private static void AddValues(Content show, List<TextBox> texts, int percentFont, int temperatureFont, int x, int y, int width, int height, TextAlign align)
    {
        bool both = show.Percent && show.Temperature;
        int row = both ? height / 2 : height;
        if (show.Percent) texts.Add(new(TextRole.Percent, percentFont, x, y, width, row, align));
        if (show.Temperature) texts.Add(new(TextRole.Temperature, temperatureFont, x, y + height - row, width, row, align));
    }

    private int Px(double size) => Math.Max(1, (int)Math.Round(size * _scale));

    private int Px(double narrow, double normal, double wide) => Px(_width switch { StripWidth.Narrow => narrow, StripWidth.Wide => wide, _ => normal });

    private int WiderGraph(Content show) => _width == StripWidth.Wide && show.Graph ? Px(35) : 0;

    private int Top(int content) => Math.Max(0, (_height - content) / 2);

    /// <summary>The built-in metrics are equally wide. An added one is as wide as its own name.</summary>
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
