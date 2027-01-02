namespace CrgMonitor.Core;

public enum ColorTheme { Aurora, Original, Neon, Sunset, Ice }

/// <summary>All colors of the strip as 0xRRGGBB. The light variants are for a light taskbar.</summary>
public static class StripColors
{
    private readonly record struct Shades(uint Cold, uint Mild, uint Warm, uint Hot);

    private static readonly Shades OnDark = new(0x5AB8FF, 0x6CCB5F, 0xFFD84D, 0xFF6464);
    private static readonly Shades OnLight = new(0x0063B1, 0x0F7B0F, 0x855B00, 0xB3261E);

    // How far below the warm limit the blend starts and where it is green.
    private const int ColdBelowWarm = 40, MildBelowWarm = 15;

    public static uint Text(bool lightTheme) => lightTheme ? 0x1A1A1Au : 0xFFFFFFu;

    public static uint Dimmed(bool lightTheme) => lightTheme ? 0x5C5C5Cu : 0xB8B8B8u;

    /// <summary>The dot of a new version. Red would look like a problem.</summary>
    public static uint News(bool lightTheme) => lightTheme ? 0xB85C00u : 0xFFB23Eu;

    /// <summary>
    /// What is under a floating strip. Over black or white it must not get closer to the texts than the taskbar is,
    /// so the light one lets less through: dark colors on a light background have less to spare.
    /// </summary>
    public static (uint Color, uint Opacity) Panel(bool lightTheme) => lightTheme ? (0xFAFAFAu, 243u) : (0x101010u, 224u);

    public const int AccentCount = 4;

    /// <summary>The built-in metrics have the first three accents, an added temperature has the one it was given.</summary>
    public static int AccentOf(StripEntry entry) => entry.Metric is { } metric ? (int)metric : entry.Color;

    public static uint Accent(ColorTheme theme, int index, bool lightTheme)
    {
        var (cpu, gpu, ram, other) = (theme, lightTheme) switch
        {
            (ColorTheme.Original, false) => (0x4CC2FFu, 0x6CCB5Fu, 0xFFB84Du, 0x3FE0C8u),
            (ColorTheme.Original, true) => (0x0063B1u, 0x0F7B0Fu, 0x8A5200u, 0x006F68u),
            (ColorTheme.Neon, false) => (0x00E5FFu, 0xFF4FD8u, 0xB6FF3Cu, 0x7C9BFFu),
            (ColorTheme.Neon, true) => (0x006F85u, 0xB5128Au, 0x456B00u, 0x3350D0u),
            (ColorTheme.Sunset, false) => (0xFF8A5Cu, 0xFF5FA2u, 0xA78BFAu, 0xFFC857u),
            (ColorTheme.Sunset, true) => (0xA83A0Cu, 0xB5155Bu, 0x6544C9u, 0x7A5900u),
            (ColorTheme.Ice, false) => (0x72EEFFu, 0x4FB4FFu, 0x8A9BFFu, 0x63F2BEu),
            (ColorTheme.Ice, true) => (0x00708Au, 0x0A5CA8u, 0x4453C9u, 0x00704Fu),
            (_, false) => (0x5EF2C2u, 0x6FA8FFu, 0xC58BFFu, 0x4FD8FFu),
            (_, true) => (0x00705Cu, 0x2A58C8u, 0x7A3FD1u, 0x00698Fu),
        };
        return index switch
        {
            0 => cpu,
            1 => gpu,
            2 => ram,
            _ => other,
        };
    }

    /// <summary>
    /// Where a temperature starts to be unusual and where it is close to the limit of the part.
    /// Ryzen throttles at 95 °C. Fast DDR5 can become unstable long before its 85 °C limit.
    /// </summary>
    public static (int Warm, int Hot) Limits(MetricKind kind) => kind switch
    {
        MetricKind.Cpu => (80, 90),
        MetricKind.Gpu => (70, 85),
        _ => (60, 70),
    };

    /// <summary>Blends from blue through green and yellow to red.</summary>
    public static uint Temperature((int Warm, int Hot) limits, double celsius, bool lightTheme)
    {
        var shades = lightTheme ? OnLight : OnDark;
        var (warm, hot) = limits;
        int cold = warm - ColdBelowWarm, mild = warm - MildBelowWarm;
        if (celsius <= mild) return Mix(shades.Cold, shades.Mild, (celsius - cold) / (mild - cold));
        if (celsius <= warm) return Mix(shades.Mild, shades.Warm, (celsius - mild) / (warm - mild));
        return Mix(shades.Warm, shades.Hot, (celsius - warm) / (hot - warm));
    }

    private static uint Mix(uint from, uint to, double share)
    {
        share = Math.Clamp(share, 0, 1);
        uint Channel(int shift)
        {
            double a = from >> shift & 0xFF, b = to >> shift & 0xFF;
            return (uint)Math.Round(a + (b - a) * share) << shift;
        }
        return Channel(16) | Channel(8) | Channel(0);
    }
}
