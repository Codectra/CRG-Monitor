using System.Globalization;

namespace CrgMonitor.Core;

/// <summary>What the report about the computer is made of. It never holds names of people or computers, nor serial numbers.</summary>
/// <param name="Gpus">Names of the graphics, first the one whose temperature the strip shows.</param>
/// <param name="Sensors">The temperatures the strip sees now.</param>
/// <param name="ServicePublishes">The temperature service runs and publishes.</param>
/// <param name="State">What the service says about itself, null when it runs an older version or does not run.</param>
public sealed record PcFacts(
    string AppVersion, string Windows, MachineInfo Machine, string? Cpu, IReadOnlyList<string> Gpus,
    IReadOnlyList<SensorReading> Sensors, bool ServiceInstalled, bool ServicePublishes, ServiceState? State, string? PawnIoVersion);

/// <summary>
/// A short text about the computer and what works on it, for the table of tried computers in the README.
/// It is in English, whatever the language of the menu, so that it can go straight into the README or an issue.
/// </summary>
public static class PcReport
{
    private const string Dash = " – ";
    /// <summary>Windows does not open an address longer than about 2080 letters.</summary>
    private const int LongestAddress = 2000;

    public static string Build(PcFacts facts)
    {
        var lines = new List<string> { "CRG Monitor " + facts.AppVersion };
        lines.Add(facts.Windows + facts.Machine.IsNotebook switch { true => ", notebook", false => ", desktop", null => "" });
        string? computer = Join(facts.Machine.Maker, facts.Machine.Model), board = Join(facts.Machine.BoardMaker, facts.Machine.BoardModel);
        // Some boards fill in the computer too, with their own name.
        if (computer is not null && computer != board) lines.Add("Computer: " + computer);
        if (board is not null) lines.Add("Board: " + board);

        lines.Add("CPU: " + (facts.Cpu ?? "unknown") + Temperature(facts, SensorId.Cpu, "CPU"));

        if (facts.Gpus.Count == 0) lines.Add("GPU: none found");
        foreach (var (index, gpu) in facts.Gpus.Index())
            lines.Add("GPU: " + gpu + (index > 0 ? "" : Value(facts, SensorId.Gpu) is double celsius ? Dash + Celsius(celsius) : Dash + "no temperature, Windows does not report it"));

        lines.Add("RAM: " + Memory(facts.Machine.Memory) + Temperature(facts, SensorId.Ram, "RAM"));

        var disks = facts.Sensors.Where(sensor => SensorId.IsDisk(sensor.Id)).ToArray();
        if (disks.Length == 0) lines.Add("Disk: no NVMe drive with a temperature");
        foreach (var disk in disks) lines.Add("Disk: " + SensorId.Title(disk.Id, "") + Dash + Celsius(disk.Celsius));

        lines.Add("Sensor chip: " + Chips(facts));

        string service = facts.ServiceInstalled ? facts.ServicePublishes ? "running" : "stopped" : facts.ServicePublishes ? "not installed, the portable version reads by itself" : "not installed";
        lines.Add($"Service: {service}, " + (facts.PawnIoVersion is { } version ? "PawnIO " + version : "PawnIO not installed"));
        return string.Join("\r\n", lines);
    }

    /// <summary>
    /// The page with a new issue on GitHub that is already filled in. Nothing is sent before the person reads it there and confirms it.
    /// A very long report loses its last lines, so that Windows opens the address.
    /// </summary>
    public static string IssueAddress(PcFacts facts)
    {
        string title = "Problem on " + (Join(facts.Machine.Maker, facts.Machine.Model) ?? Join(facts.Machine.BoardMaker, facts.Machine.BoardModel) ?? facts.Cpu ?? "my computer");
        string[] report = Build(facts).Split("\r\n");
        string address = Address(report);
        for (int kept = report.Length - 1; address.Length > LongestAddress && kept > 0; kept--) address = Address([.. report.Take(kept), "…"]);
        return address;

        string Address(string[] lines) => "https://github.com/Codectra/CRG-Monitor/issues/new?title=" + Escape(title) + "&body=" + Escape(
            "**What does not work?**\n\n<!-- Write it here, in any language. A picture helps too. -->\n\n\n**About this PC**\n\n```\n" + string.Join("\n", lines) + "\n```\n");
        static string Escape(string text) => Uri.EscapeDataString(text).Replace("%20", "+");
    }

    /// <summary>The usual name of a chip on the motherboard, null when it is not known here.</summary>
    public static string? ChipName(int id)
    {
        if (id == 0xD42A) return "Nuvoton NCT6796D-R";
        string? nuvoton = (id & 0xFFF0) switch
        {
            0xC730 => "NCT6683",
            0xD440 => "NCT6686",
            0xD590 => "NCT6687",
            _ => (id & 0xFFF8) switch
            {
                0xB470 => "NCT6775",
                0xC330 => "NCT6776",
                0xC560 => "NCT6779",
                0xC800 => "NCT6791",
                0xC910 => "NCT6792",
                0xD120 => "NCT6793",
                0xD350 => "NCT6795",
                0xD420 => "NCT6796",
                0xD428 => "NCT6798",
                0xD450 => "NCT6797",
                0xD800 => "NCT6799/NCT6701",
                _ => null,
            },
        };
        if (nuvoton is not null) return "Nuvoton " + nuvoton;
        return id is >= 0x8600 and <= 0x87FF ? $"ITE IT{id:X4}" : null;
    }

    private static string Chips(PcFacts facts)
    {
        var chips = facts.State?.ChipIds ?? [];
        if (chips.Count == 0) return "none found, " + Why(facts, "Board");
        string names = string.Join(", ", chips.Select(id => ChipName(id) is { } name ? $"{name} (0x{id:X4})" : $"0x{id:X4}"));
        int sensors = facts.Sensors.Count(sensor => sensor.Id.StartsWith("board:", StringComparison.Ordinal));
        return sensors == 0 ? names + Dash + "no temperature, " + Why(facts, "Board") : names + ", " + Count(sensors, "sensor");
    }

    private static string Memory(IReadOnlyList<MemoryModule> modules)
    {
        if (modules.Count == 0) return "unknown";
        string gigabytes = (modules.Sum(module => (long)module.SizeMb) / 1024.0).ToString("0.#", CultureInfo.InvariantCulture);
        string type = modules[0].Type.Length > 0 ? " " + modules[0].Type : "";
        return $"{gigabytes} GB{type}, " + Count(modules.Count, "module");
    }

    /// <summary>The temperature, or why there is none. The service reads it, so it knows why.</summary>
    private static string Temperature(PcFacts facts, string id, string part) =>
        Value(facts, id) is double celsius ? Dash + Celsius(celsius) : Dash + "no temperature, " + Why(facts, part);

    private static string Why(PcFacts facts, string part)
    {
        if (!facts.ServicePublishes) return facts.ServiceInstalled ? "the service is not running" : "the service is not installed";
        if (facts.State is null) return "the service is older and does not say why";
        string prefix = part + ": ";
        foreach (string line in facts.State.Text.Split('\n'))
            if (line.StartsWith(prefix, StringComparison.Ordinal)) return line[prefix.Length..];
        return "no value yet";
    }

    private static double? Value(PcFacts facts, string id)
    {
        foreach (var sensor in facts.Sensors)
            if (sensor.Id == id) return sensor.Celsius;
        return null;
    }

    private static string Celsius(double celsius) => celsius.ToString("F1", CultureInfo.InvariantCulture) + " °C";

    private static string Count(int count, string what) => $"{count} {what}{(count == 1 ? "" : "s")}";

    private static string? Join(string? first, string? second) =>
        first is null && second is null ? null : string.Join(" ", new[] { first, second }.Where(part => part is not null));
}
