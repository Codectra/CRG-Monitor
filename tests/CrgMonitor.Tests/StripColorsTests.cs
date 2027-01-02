public class StripColorsTests
{
    private const uint DarkTaskbar = 0x1C1C1C, LightTaskbar = 0xEEEEEE;

    public static TheoryData<ColorTheme, int, bool> Accents()
    {
        var data = new TheoryData<ColorTheme, int, bool>();
        foreach (var theme in Enum.GetValues<ColorTheme>())
            foreach (int index in Enumerable.Range(0, StripColors.AccentCount))
                foreach (bool light in new[] { true, false })
                    data.Add(theme, index, light);
        return data;
    }

    [Theory]
    [MemberData(nameof(Accents))]
    public void Every_accent_is_readable(ColorTheme theme, int index, bool light) =>
        Assert.True(Contrast(StripColors.Accent(theme, index, light), light) >= 4.5);

    [Theory]
    [MemberData(nameof(Accents))]
    public void No_accent_looks_white_or_gray(ColorTheme theme, int index, bool light)
    {
        uint color = StripColors.Accent(theme, index, light);
        uint[] channels = [color >> 16 & 0xFF, color >> 8 & 0xFF, color & 0xFF];
        Assert.True(channels.Max() - channels.Min() >= 0x60, $"{color:X6}");
    }

    [Fact]
    public void One_theme_has_different_colors()
    {
        foreach (var theme in Enum.GetValues<ColorTheme>())
            foreach (bool light in new[] { true, false })
                Assert.Equal(StripColors.AccentCount, Enumerable.Range(0, StripColors.AccentCount).Select(index => StripColors.Accent(theme, index, light)).Distinct().Count());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_temperature_is_readable(bool light)
    {
        foreach (int hot in StripEntry.LimitChoices)
            for (double celsius = 1; celsius <= 125; celsius += 0.5)
                Assert.True(Contrast(StripColors.Temperature((hot - 10, hot), celsius, light), light) >= 4.5, $"{hot} {celsius}");
    }

    [Theory]
    [InlineData(MetricKind.Cpu, 80, 90)]
    [InlineData(MetricKind.Gpu, 70, 85)]
    [InlineData(MetricKind.Ram, 60, 70)]
    [InlineData(null, 45, 55)]
    public void Temperature_color_goes_from_blue_through_yellow_to_red(MetricKind? kind, int warm, int hot)
    {
        var entry = kind is { } metric ? StripEntry.For(metric) : new StripEntry("board:1", Limit: 55);
        uint Color(double celsius) => StripColors.Temperature(entry.Limits, celsius, lightTheme: false);
        Assert.Equal(0x5AB8FFu, Color(warm - 40));
        Assert.Equal(0x5AB8FFu, Color(1));
        Assert.Equal(0x6CCB5Fu, Color(warm - 15));
        Assert.Equal(0xFFD84Du, Color(warm));
        Assert.Equal(0xFF6464u, Color(hot));
        Assert.Equal(0xFF6464u, Color(120));
        uint between = Color((warm + hot) / 2.0);
        Assert.InRange(between >> 8 & 0xFF, 0x65u, 0xD7u);
    }

    /// <summary>Anything can be behind a floating strip, in the worst case something black or white.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void On_the_panel_every_text_is_readable_over_anything(bool light)
    {
        var (panel, opacity) = StripColors.Panel(light);
        Assert.InRange(opacity, 200u, 254u); // a bit of the background is visible
        var texts = new List<uint> { StripColors.Text(light), StripColors.Dimmed(light) };
        foreach (var theme in Enum.GetValues<ColorTheme>()) texts.AddRange(Enumerable.Range(0, StripColors.AccentCount).Select(index => StripColors.Accent(theme, index, light)));
        for (double celsius = 1; celsius <= 125; celsius += 0.5) texts.Add(StripColors.Temperature((70, 80), celsius, light));
        foreach (uint behind in (uint[])[0, 255])
        {
            uint gray = ((panel & 0xFF) * opacity + behind * (255 - opacity)) / 255, background = gray << 16 | gray << 8 | gray;
            Assert.All(texts, text => Assert.True(Contrast(text, background) >= 4.5, $"{text:X6} on {background:X6}: {Contrast(text, background):F2}"));
            Assert.True(Contrast(StripColors.News(light), background) >= 3); // enough for a dot
        }
        Assert.Equal(panel & 0xFF, panel >> 16);
    }

    private static double Contrast(uint color, bool light) => Contrast(color, light ? LightTaskbar : DarkTaskbar);

    /// <summary>Contrast ratio from WCAG. Normal text needs at least 4.5.</summary>
    private static double Contrast(uint color, uint background)
    {
        double a = Luminance(color), b = Luminance(background);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(uint color)
    {
        static double Linear(uint channel)
        {
            double c = channel / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(color >> 16 & 0xFF) + 0.7152 * Linear(color >> 8 & 0xFF) + 0.0722 * Linear(color & 0xFF);
    }
}
