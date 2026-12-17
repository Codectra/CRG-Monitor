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

    public static string Percent(double? value) => Format(value, "%");

    public static string Temperature(double? value) => Format(value, "°");

    private static string Format(double? value, string unit) => value is double v
        ? Number((int)Math.Round(v, MidpointRounding.AwayFromZero)) + unit
        : Missing;
}
