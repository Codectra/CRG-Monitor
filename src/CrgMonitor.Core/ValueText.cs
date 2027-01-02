using System.Globalization;

namespace CrgMonitor.Core;

public static class ValueText
{
    public const string Missing = "–";

    public static string Name(MetricKind kind) => kind switch
    {
        MetricKind.Cpu => "CPU",
        MetricKind.Gpu => "GPU",
        _ => "RAM",
    };

    public static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>As the settings store it, always with a point.</summary>
    public static string Seconds(int ms) => (ms / 1000.0).ToString(CultureInfo.InvariantCulture);

    /// <summary>Most of the languages write a comma in a number.</summary>
    public static string Seconds(int ms, Language language) =>
        (language is Language.English or Language.Chinese or Language.Japanese ? Seconds(ms) : Seconds(ms).Replace('.', ',')) + " s";

    public static string Percent(double? value) => Format(value, "%");

    public static string Temperature(double? value) => Format(value, "°");

    private static string Format(double? value, string unit) => value is double v
        ? Number((int)Math.Round(v, MidpointRounding.AwayFromZero)) + unit
        : Missing;
}
