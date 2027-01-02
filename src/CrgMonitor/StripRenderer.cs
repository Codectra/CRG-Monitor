using CrgMonitor.Core;

namespace CrgMonitor;

/// <summary>Draws the strip into a 32-bit bitmap with per-pixel transparency. StripLayout decides where things go.</summary>
internal sealed unsafe class StripRenderer : IDisposable
{
    private const uint White = 0xFFFFFF, ObjectFont = 6;
    private const int TransparentBackground = 1, AntialiasedQuality = 4, SemiBold = 600;
    private const double MaxTaskbarShare = 0.4, MinimumMargin = 2;
    /// <summary>A floating strip never gets smaller than this, a smaller text could not be read anyway.</summary>
    private const double SmallestScale = 0.3;
    private const double CornerRadius = 8;
    /// <summary>The thin line around a floating strip. Without it a dark strip would be lost over a dark window.</summary>
    private const uint BorderOpacity = 28;
    /// <summary>The lines between items. They must be seen on any taskbar, but less than the numbers.</summary>
    private const uint LineOpacity = 70;
    /// <summary>Nearly invisible, but enough for Windows to send mouse clicks to the strip.</summary>
    private const uint ClickablePixel = 0x01000000;
    /// <summary>Height of capital letters and digits in Segoe UI relative to the font size.</summary>
    private const double DigitShare = 0.7;
    /// <summary>How far letters of a name can reach below the digits, for example the small two of H₂O.</summary>
    private const double DescentShare = 0.2;
    /// <summary>How strong a graph behind text is, in percent. The text must stay readable.</summary>
    private const uint BackdropStrength = 42;

    /// <summary>A font and the distance from the top of its text cell to the top of its digits.</summary>
    private readonly record struct Font(nint Handle, int DigitTop, int DigitHeight);

    private readonly nint _dc = Native.CreateCompatibleDC(0);
    private readonly nint _originalBitmap, _originalFont;
    private readonly Dictionary<(int Size, bool Vertical), Font> _fonts = [];
    private nint _bitmap;
    private uint* _pixels;
    private uint[] _canvas = [], _panel = [];
    private (int Width, int Height, double Scale, bool LightTheme) _panelLook;
    private byte[] _graph = [];
    private int _width, _height;
    private double _scale;
    private bool _ramTemperature;

    public StripRenderer()
    {
        _bitmap = CreateBitmap(1, 1, out _pixels);
        _originalBitmap = Native.SelectObject(_dc, _bitmap);
        _originalFont = Native.GetCurrentObject(_dc, ObjectFont);
        Native.SetTextColor(_dc, White);
        Native.SetBkMode(_dc, TransparentBackground);
    }

    public nint Dc => _dc;

    /// <summary>A taskbar at the left or the right edge of the screen is higher than wide.</summary>
    public static bool IsAtSide(int height, int width) => height > width;

    /// <summary>The smallest length of a strip on the taskbar, which is its height on a taskbar at a side of the screen.</summary>
    /// <param name="height">Of the taskbar.</param>
    public int Least(AppSettings settings, int height, int width, uint dpi)
    {
        var plan = Fit(settings, height, width, dpi, available: 0);
        return IsAtSide(height, width) ? plan.Height : plan.Width;
    }

    /// <summary>The size that no look of a floating strip exceeds, also when every item has the one in which it is the largest.</summary>
    /// <param name="height">Of the free part of the screen, and so is the width.</param>
    public Size Largest(AppSettings settings, int height, int width, uint dpi)
    {
        var tried = AppSettings.Parse(settings.Serialize());
        foreach (var entry in tried.Entries.ToArray()) tried.Update(entry with { Mode = DisplayMode.Both, Style = null, Width = null });
        var largest = new Size();
        var items = new int[tried.Entries.Count(entry => entry.Visible)];
        int around = 0;
        foreach (var style in Enum.GetValues<StripStyle>())
            foreach (var stripWidth in Enum.GetValues<StripWidth>())
            {
                (tried.Style, tried.Width) = (style, stripWidth);
                var plan = Fit(tried, height, width, dpi, width);
                largest = new(Math.Max(largest.Width, plan.Width), Math.Max(largest.Height, plan.Height));
                around = Math.Max(around, plan.Width - plan.Items.Sum(item => item.Width));
                foreach (var (index, item) in plan.Items.Index()) items[index] = Math.Max(items[index], item.Width);
            }
        return tried.Placement == StripPlacement.Vertical ? largest : largest with { Width = Math.Min(width, around + items.Sum()) };
    }

    /// <param name="height">Of the taskbar. For a floating strip of the free part of its screen, and so is the width.</param>
    /// <param name="news">Puts a small dot into the corner, because the menu has something new.</param>
    /// <param name="free">The length of the free part of the taskbar.</param>
    public Size Draw(AppSettings settings, Snapshot snapshot, Func<StripEntry, History> history, int height, int width, uint dpi, bool lightTheme, bool news = false, int free = int.MaxValue)
    {
        // Once seen, the RAM temperature keeps its place, so a short outage does not move the strip.
        _ramTemperature |= snapshot.Temperature(SensorId.Ram) is not null;
        bool floating = !settings.Placement.IsOnTaskbar();
        var plan = Fit(settings, height, width, dpi, floating ? width : Math.Min(free, (int)(width * MaxTaskbarShare)));
        EnsureBitmap(plan.Width, plan.Height);
        uint textColor = StripColors.Text(lightTheme);

        // GDI text has no transparency: draw it white on black and use the brightness as opacity.
        new Span<uint>(_pixels, _width * _height).Clear();
        foreach (var item in plan.Items)
            foreach (var box in item.Texts)
                DrawText(box, TextFor(box.Role, item, snapshot));
        Native.GdiFlush();

        if (floating) Panel(lightTheme).CopyTo(_canvas);
        else Array.Fill(_canvas, ClickablePixel);
        foreach (var item in plan.Items)
        {
            uint accent = StripColors.Accent(settings.Theme, StripColors.AccentOf(item.Entry), lightTheme);
            if (item.Graph is { } graph) DrawGraph(graph, item.Entry.Graph ?? settings.Graph, history(item.Entry), GraphPercent(item.Entry, snapshot), accent, textColor);
            foreach (var box in item.Texts)
                BlendText(box, box.Role switch
                {
                    TextRole.Label => accent,
                    TextRole.Temperature => TemperatureColor(item.Entry, snapshot.Temperature(item.Entry.Sensor), lightTheme),
                    _ => textColor,
                });
        }
        foreach (var line in plan.Lines) Fill(line.X, line.Y, line.Width, line.Height, textColor, LineOpacity);
        if (plan.Items.Length == 0) DrawDot(textColor);
        if (news) DrawNews(StripColors.News(lightTheme), floating ? _scale : 0);
        _canvas.AsSpan().CopyTo(new Span<uint>(_pixels, _canvas.Length));
        return new(_width, _height);
    }

    /// <summary>Lays the strip out as large as the scaling of the screen says, or smaller when it would not fit.</summary>
    private StripPlan Fit(AppSettings settings, int height, int width, uint dpi, int available)
    {
        bool floating = !settings.Placement.IsOnTaskbar(), side = !floating && IsAtSide(height, width);
        double scale = dpi / 96.0;
        // On a taskbar lower than the standard one everything shrinks to fit, and so it does on a very narrow one.
        if (side) scale = Math.Min(scale, (double)width / StripLayout.SideWidth);
        else if (!floating) scale = Math.Min(scale, height / (StripLayout.ContentHeight + 2 * MinimumMargin));
        var plan = Plan();
        // So does a floating strip with many items on a small screen. Rounding can make it a bit larger again.
        while ((floating && plan.Height > height || (floating || side) && plan.Width > width) && scale > SmallestScale)
        {
            scale *= Math.Min(0.99, Math.Min((double)height / plan.Height, (double)width / plan.Width));
            plan = Plan();
        }
        return plan;

        StripPlan Plan()
        {
            if (scale != _scale)
            {
                _scale = scale;
                ReleaseFonts();
            }
            return StripLayout.Build(settings, _ramTemperature, scale, height, available, Measure, side ? width : 0);
        }
    }

    public void Dispose()
    {
        ReleaseFonts();
        Native.SelectObject(_dc, _originalBitmap);
        Native.DeleteObject(_bitmap);
        Native.DeleteDC(_dc);
    }

    private void DrawText(in TextBox box, string text)
    {
        var font = SelectFont(box.FontSize, box.Vertical);
        int length = TextWidth(text);
        int x, y;
        if (box.Vertical)
        {
            x = box.X + (box.Width - font.DigitHeight) / 2 - font.DigitTop;
            y = box.Y + (box.Height + length) / 2;
        }
        else
        {
            int free = box.Width - length;
            x = box.X + box.Align switch { TextAlign.Left => 0, TextAlign.Center => free / 2, _ => free };
            y = box.Y + (box.Height - font.DigitHeight) / 2 - font.DigitTop;
        }
        Native.TextOutW(_dc, x, y, text, text.Length);
    }

    /// <summary>Puts the text drawn by GDI over the canvas in the given color.</summary>
    private void BlendText(in TextBox box, uint color)
    {
        int below = box.Role == TextRole.Label && !box.Vertical ? (int)Math.Round(box.FontSize * DescentShare) : 0;
        for (int y = Math.Max(0, box.Y); y < Math.Min(_height, box.Y + box.Height + below); y++)
            for (int x = Math.Max(0, box.X); x < Math.Min(_width, box.X + box.Width); x++)
                Blend(y * _width + x, color, _pixels[y * _width + x] >> 8 & 0xFF);
    }

    private void DrawGraph(in GraphBox box, GraphStyle style, History values, double? current, uint accent, uint textColor)
    {
        if (box.Kind == GraphKind.Bar)
        {
            Fill(box.X, box.Y, box.Width, box.Height, textColor, 40);
            if (current is double load) Fill(box.X, box.Y, (int)Math.Round(box.Width * load / 100), box.Height, accent, 255);
            return;
        }

        bool behindText = box.Kind == GraphKind.Backdrop;
        Fill(box.X, box.Y, box.Width, box.Height, textColor, behindText ? 18u : 24u);
        int size = box.Width * box.Height;
        if (_graph.Length < size) _graph = new byte[size];
        GraphRaster.Draw(style, values, box.Width, box.Height, _scale, _graph);
        for (int y = 0; y < box.Height; y++)
            for (int x = 0; x < box.Width; x++)
            {
                uint opacity = _graph[y * box.Width + x];
                if (opacity != 0 && behindText) opacity = opacity * BackdropStrength / 100 * (255 - TextNear(box.X + x, box.Y + y)) / 255;
                Blend((box.Y + y) * _width + box.X + x, accent, opacity);
            }
    }

    /// <summary>The strongest text pixel around a point. The graph fades there, so small text stands out from it.</summary>
    private uint TextNear(int x, int y)
    {
        int radius = Math.Max(1, (int)Math.Round(1.5 * _scale));
        uint strongest = 0;
        for (int ny = Math.Max(0, y - radius); ny <= Math.Min(_height - 1, y + radius); ny++)
            for (int nx = Math.Max(0, x - radius); nx <= Math.Min(_width - 1, x + radius); nx++)
                strongest = Math.Max(strongest, _pixels[ny * _width + nx] >> 8 & 0xFF);
        return strongest;
    }

    private void DrawDot(uint color)
    {
        int size = Math.Max(2, (int)Math.Round(4 * _scale));
        Fill((_width - size) / 2, (_height - size) / 2, size, size, color, 160);
    }

    /// <summary>The background of a floating strip. It changes only with the size, so it is not drawn again for every value.</summary>
    private uint[] Panel(bool lightTheme)
    {
        var look = (_width, _height, _scale, lightTheme);
        if (look == _panelLook) return _panel;
        (_panelLook, _panel) = (look, new uint[_width * _height]);
        var (color, opacity) = StripColors.Panel(lightTheme);
        uint border = StripColors.Text(lightTheme);
        double radius = CornerRadius * _scale, line = Math.Max(1, Math.Floor(_scale));
        for (int y = 0; y < _height; y++)
            for (int x = 0; x < _width; x++)
            {
                // How far the middle of the pixel is from the rounded edge, inside it is negative.
                double right = Math.Abs(x + 0.5 - _width / 2.0) - _width / 2.0 + radius, down = Math.Abs(y + 0.5 - _height / 2.0) - _height / 2.0 + radius;
                double outside = Math.Sqrt(Math.Pow(Math.Max(right, 0), 2) + Math.Pow(Math.Max(down, 0), 2)) + Math.Min(Math.Max(right, down), 0) - radius;
                double covered = Math.Clamp(0.5 - outside, 0, 1), inner = Math.Clamp(0.5 - outside - line, 0, 1);
                ref uint pixel = ref _panel[y * _width + x];
                pixel = Blend(pixel, color, (uint)Math.Round(covered * opacity));
                pixel = Blend(pixel, border, (uint)Math.Round((covered - inner) * BorderOpacity));
            }
        return _panel;
    }

    /// <summary>A round dot in the empty space right of the last item.</summary>
    /// <param name="further">How much further from the corner, so that it does not touch the line around a floating strip.</param>
    private void DrawNews(uint color, double further)
    {
        double radius = 2.5 * _scale, centerX = _width - radius - _scale - further, centerY = radius + 4 * _scale + further;
        for (int y = 0; y < Math.Min(_height, centerY + radius + 1); y++)
            for (int x = Math.Max(0, (int)(centerX - radius - 1)); x < _width; x++)
            {
                double outside = Math.Sqrt(Math.Pow(x + 0.5 - centerX, 2) + Math.Pow(y + 0.5 - centerY, 2)) - radius;
                Blend(y * _width + x, color, (uint)(Math.Clamp(0.5 - outside, 0, 1) * 255));
            }
    }

    private void Fill(int left, int top, int width, int height, uint color, uint opacity)
    {
        for (int y = Math.Max(0, top); y < Math.Min(_height, top + height); y++)
            for (int x = Math.Max(0, left); x < Math.Min(_width, left + width); x++)
                Blend(y * _width + x, color, opacity);
    }

    private void Blend(int index, uint rgb, uint opacity) => _canvas[index] = Blend(_canvas[index], rgb, opacity);

    /// <summary>Draws one pixel over what is already there. The canvas holds premultiplied colors.</summary>
    private static uint Blend(uint below, uint rgb, uint opacity)
    {
        if (opacity == 0) return below;
        uint keep = 255 - opacity;
        uint alpha = opacity + (below >> 24) * keep / 255;
        uint red = ((rgb >> 16 & 0xFF) * opacity + (below >> 16 & 0xFF) * keep) / 255;
        uint green = ((rgb >> 8 & 0xFF) * opacity + (below >> 8 & 0xFF) * keep) / 255;
        uint blue = ((rgb & 0xFF) * opacity + (below & 0xFF) * keep) / 255;
        return alpha << 24 | red << 16 | green << 8 | blue;
    }

    private static string TextFor(TextRole role, StripItem item, Snapshot snapshot) => role switch
    {
        TextRole.Label => item.Label,
        TextRole.Percent => ValueText.Percent(GraphPercent(item.Entry, snapshot)),
        _ => ValueText.Temperature(snapshot.Temperature(item.Entry.Sensor)),
    };

    private static uint TemperatureColor(StripEntry entry, double? celsius, bool lightTheme) =>
        celsius is double known ? StripColors.Temperature(entry.Limits, known, lightTheme) : StripColors.Dimmed(lightTheme);

    /// <summary>The load of a built-in metric, or where an added temperature is on its graph.</summary>
    public static double? GraphPercent(StripEntry entry, Snapshot snapshot) => entry.Metric switch
    {
        MetricKind.Cpu => snapshot.CpuLoad,
        MetricKind.Gpu => snapshot.GpuLoad,
        MetricKind.Ram => snapshot.RamLoad,
        _ => LoadMath.TemperaturePercent(snapshot.Temperature(entry.Id), entry.Limit),
    };

    private int Measure(string text, int fontSize)
    {
        SelectFont(fontSize, vertical: false);
        return TextWidth(text);
    }

    private int TextWidth(string text)
    {
        Native.GetTextExtentPoint32W(_dc, text, text.Length, out var size);
        return size.Width;
    }

    private Font SelectFont(int size, bool vertical)
    {
        if (_fonts.TryGetValue((size, vertical), out var font))
        {
            Native.SelectObject(_dc, font.Handle);
            return font;
        }
        int angle = vertical ? 900 : 0;
        nint handle = Native.CreateFontW(-size, 0, angle, angle, SemiBold, 0, 0, 0, 1, 0, 0, AntialiasedQuality, 0, "Segoe UI");
        Native.SelectObject(_dc, handle);
        Native.GetTextMetricsW(_dc, out var metric);
        int digits = (int)Math.Round(size * DigitShare);
        return _fonts[(size, vertical)] = new(handle, metric.Ascent - digits, digits);
    }

    private void ReleaseFonts()
    {
        Native.SelectObject(_dc, _originalFont);
        foreach (var font in _fonts.Values) Native.DeleteObject(font.Handle);
        _fonts.Clear();
    }

    private void EnsureBitmap(int width, int height)
    {
        if (width == _width && height == _height) return;
        nint bitmap = CreateBitmap(width, height, out uint* pixels);
        if (bitmap == 0) throw new InvalidOperationException($"Cannot create a {width}x{height} bitmap.");
        Native.SelectObject(_dc, bitmap);
        Native.DeleteObject(_bitmap);
        _bitmap = bitmap;
        _pixels = pixels;
        _width = width;
        _height = height;
        _canvas = new uint[width * height];
    }

    private static nint CreateBitmap(int width, int height, out uint* pixels)
    {
        var info = new BitmapInfoHeader { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        return Native.CreateDIBSection(0, info, 0, out pixels, 0, 0);
    }
}
