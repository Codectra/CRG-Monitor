namespace CrgMonitor.Core;

public enum DisplayMode { Number, Graph, Both }

/// <summary>The built-in metrics, which have a load and a temperature.</summary>
public enum MetricKind { Cpu, Gpu, Ram }

/// <summary>
/// One item of the strip: a built-in metric, or a temperature that the user added and named.
/// The id of an added one is the id of its sensor, so every sensor can be there only once.
/// </summary>
/// <param name="Limit">From how many °C an added temperature is red.</param>
/// <param name="Color">Which accent of the color theme an added temperature has.</param>
public sealed record StripEntry(string Id, bool Visible = true, DisplayMode Mode = DisplayMode.Both, int Limit = 0, int Color = 0, string Name = "")
{
    /// <summary>A look of its own. Null means the same one as the whole strip has.</summary>
    public StripStyle? Style { get; init; }
    public GraphStyle? Graph { get; init; }
    public StripWidth? Width { get; init; }

    public const int MaxNameLength = 12;

    public static readonly int[] LimitChoices = [50, 55, 60, 70, 80, 90, 100];

    private const int WarmBelowLimit = 10;

    /// <summary>Null for a temperature that the user added.</summary>
    public MetricKind? Metric => Id switch
    {
        "cpu" => MetricKind.Cpu,
        "gpu" => MetricKind.Gpu,
        "ram" => MetricKind.Ram,
        _ => null,
    };

    public string Title => Metric is { } metric ? ValueText.Name(metric) : Name;

    /// <summary>The name as the strip shows it.</summary>
    public string Label => Title + ":";

    /// <summary>The sensor with the temperature of this item.</summary>
    public string Sensor => Metric switch
    {
        MetricKind.Cpu => SensorId.Cpu,
        MetricKind.Gpu => SensorId.Gpu,
        MetricKind.Ram => SensorId.Ram,
        _ => Id,
    };

    public (int Warm, int Hot) Limits => Metric is { } metric ? StripColors.Limits(metric) : (Limit - WarmBelowLimit, Limit);

    public static StripEntry For(MetricKind kind) => new(ValueText.Name(kind).ToLowerInvariant());

    /// <summary>Removes what a one-line label cannot show. May return an empty name.</summary>
    public static string CleanName(string name)
    {
        string clean = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (clean.Length <= MaxNameLength) return clean;
        int length = char.IsHighSurrogate(clean[MaxNameLength - 1]) ? MaxNameLength - 1 : MaxNameLength;
        return clean[..length].TrimEnd();
    }
}

/// <param name="Detail">What else is known about the sensor, for example how it is connected.</param>
public readonly record struct SensorReading(string Id, double Celsius, string Detail = "")
{
    /// <summary>What the menu calls the sensor.</summary>
    /// <param name="motherboard">The word for a motherboard in the language of the menu.</param>
    public string Title(string motherboard) => SensorId.Title(Id, motherboard) + (Detail.Length > 0 ? ": " + Detail : "");
}

/// <summary>Stable names of temperature sensors, as the settings store them.</summary>
public static class SensorId
{
    public const string Cpu = "temp:cpu", Gpu = "temp:gpu", Ram = "temp:ram";

    private const string SlotPrefix = "ram:", BoardPrefix = "board:", DiskPrefix = "disk:";

    public static string Slot(int number) => SlotPrefix + ValueText.Number(number);

    public static string Board(int number) => BoardPrefix + ValueText.Number(number);

    public static string Disk(string model) => DiskPrefix + model.Replace(';', ' ').Trim();

    public static bool IsDisk(string id) => id.Length > DiskPrefix.Length && id.StartsWith(DiskPrefix, StringComparison.Ordinal);

    public static bool IsKnown(string id) =>
        id is Cpu or Gpu or Ram || NumberOf(id, SlotPrefix, RamSensors.SlotCount) || NumberOf(id, BoardPrefix, BoardSensors.Count) || IsDisk(id);

    /// <summary>What the menu calls a sensor.</summary>
    /// <param name="motherboard">The word for a motherboard in the language of the menu.</param>
    public static string Title(string id, string motherboard) => id switch
    {
        Cpu => "CPU",
        Gpu => "GPU",
        Ram => "RAM",
        _ when id.StartsWith(SlotPrefix, StringComparison.Ordinal) => "RAM " + id[SlotPrefix.Length..],
        _ when id.StartsWith(BoardPrefix, StringComparison.Ordinal) => motherboard + " " + id[BoardPrefix.Length..],
        _ => id[(id.IndexOf(':') + 1)..],
    };

    /// <summary>A short name to start with, until the user enters a better one.</summary>
    public static string DefaultName(string id) => IsDisk(id) ? "SSD" : Title(id, "MB");

    /// <summary>From how many °C a sensor of this kind is usually red.</summary>
    public static int DefaultLimit(string id) => id switch
    {
        Cpu => 90,
        Gpu => 80,
        _ => IsDisk(id) ? 80 : 70,
    };

    /// <summary>Everything that can be read right now, in the order in which the menu offers it.</summary>
    /// <param name="disks">Models of disks with their temperatures, always in the same order.</param>
    public static SensorReading[] Collect(Temperatures service, double? gpu, IEnumerable<(string Model, double? Celsius)> disks)
    {
        var all = new List<SensorReading>();
        void Add(string id, double? celsius, string? detail = null)
        {
            if (celsius is double known) all.Add(new(id, known, detail ?? ""));
        }
        Add(Cpu, service.Cpu);
        Add(Gpu, gpu);
        Add(Ram, service.Ram);
        foreach (var (index, celsius) in (service.Slots ?? []).Index()) Add(Slot(index + 1), celsius);
        foreach (var (index, celsius) in (service.Board ?? []).Index()) Add(Board(index + 1), celsius, BoardSensors.SourceName(service.BoardSources?[index] ?? 0));
        var used = new HashSet<string>();
        foreach (var (model, celsius) in disks)
        {
            // Two disks of the same model need different ids, also while one of them has no value.
            string id = Disk(model);
            for (int copy = 2; !used.Add(id); copy++) id = Disk($"{model} #{ValueText.Number(copy)}");
            Add(id, celsius);
        }
        return all.ToArray();
    }

    private static bool NumberOf(string id, string prefix, int count)
    {
        for (int number = 1; number <= count; number++)
            if (id == prefix + ValueText.Number(number)) return true;
        return false;
    }
}
