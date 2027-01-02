public class PcReportTests
{
    /// <summary>The desktop of the author, as the table in the README describes it.</summary>
    private static PcFacts Desktop() => new(
        AppVersion: "1.0.0",
        Windows: "Windows 11 Pro 26H2 (26300.1000)",
        Machine: new(null, null, "ASRock", "X870 Steel Legend WiFi", false, [new(32768, "DDR5"), new(32768, "DDR5")]),
        Cpu: "AMD Ryzen 7 9800X3D 8-Core Processor",
        Gpus: ["AMD Radeon RX 9070 XT"],
        Sensors:
        [
            new(SensorId.Cpu, 72), new(SensorId.Gpu, 34), new(SensorId.Ram, 40.8), new(SensorId.Slot(2), 40.2), new(SensorId.Slot(4), 40.8),
            new(SensorId.Board(1), 30, "Thermistor 16"), new(SensorId.Board(2), 35, "Thermistor 14"), new(SensorId.Board(3), 43.5, "Thermistor 15"),
            new(SensorId.Board(4), 72, "CPU (AMD TSI)"), new(SensorId.Disk("Samsung SSD 990 PRO 4TB"), 40),
        ],
        ServiceInstalled: true,
        ServicePublishes: true,
        State: new([0xD441], ""),
        PawnIoVersion: "2.0.1");

    private static string[] Lines(PcFacts facts) => PcReport.Build(facts).Split("\r\n");

    [Fact]
    public void Everything_that_works_is_listed_with_its_temperature()
    {
        Assert.Equal(
            """
            CRG Monitor 1.0.0
            Windows 11 Pro 26H2 (26300.1000), desktop
            Board: ASRock X870 Steel Legend WiFi
            CPU: AMD Ryzen 7 9800X3D 8-Core Processor – 72.0 °C
            GPU: AMD Radeon RX 9070 XT – 34.0 °C
            RAM: 64 GB DDR5, 2 modules – 40.8 °C
            Disk: Samsung SSD 990 PRO 4TB – 40.0 °C
            Sensor chip: Nuvoton NCT6686 (0xD441), 4 sensors
            Service: running, PawnIO 2.0.1
            """.ReplaceLineEndings("\r\n"),
            PcReport.Build(Desktop()));
    }

    /// <summary>What GitHub reads from the address and puts into the new issue.</summary>
    private static (string Title, string Body) Issue(PcFacts facts)
    {
        string address = PcReport.IssueAddress(facts);
        const string page = "https://github.com/Codectra/CRG-Monitor/issues/new?";
        Assert.StartsWith(page, address);
        Assert.InRange(address.Length, page.Length, 2000); // Windows does not open a longer one
        Assert.All(address, letter => Assert.InRange(letter, '!', '~'));
        var parts = address[page.Length..].Split('&').Select(part => part.Split('=')).ToDictionary(part => part[0], part => Uri.UnescapeDataString(part[1].Replace('+', ' ')));
        Assert.Equal(["title", "body"], parts.Keys);
        return (parts["title"], parts["body"]);
    }

    [Fact]
    public void An_issue_is_filled_in_with_the_report()
    {
        var (title, body) = Issue(Desktop());

        Assert.Equal("Problem on ASRock X870 Steel Legend WiFi", title);
        Assert.StartsWith("**What does not work?**\n", body);
        Assert.EndsWith("```\n" + PcReport.Build(Desktop()).ReplaceLineEndings("\n") + "\n```\n", body);
    }

    [Fact]
    public void The_title_of_an_issue_names_what_is_known_about_the_computer()
    {
        var machine = Desktop().Machine with { Maker = "Micro-Star", Model = "GE72 & Co. #1 + 50%=?" };
        Assert.Equal("Problem on Micro-Star GE72 & Co. #1 + 50%=?", Issue(Desktop() with { Machine = machine }).Title);
        machine = new(null, null, null, null, null, []);
        Assert.Equal("Problem on AMD Ryzen 7 9800X3D 8-Core Processor", Issue(Desktop() with { Machine = machine }).Title);
        Assert.Equal("Problem on my computer", Issue(Desktop() with { Machine = machine, Cpu = null }).Title);
    }

    [Fact]
    public void A_report_too_long_for_an_address_loses_its_last_lines()
    {
        var disks = Enumerable.Range(1, 60).Select(number => new SensorReading(SensorId.Disk($"Диск {number}"), 40));
        var facts = Desktop() with { Sensors = [.. Desktop().Sensors, .. disks] };

        string body = Issue(facts).Body;

        string[] lines = body.Split('\n'), all = Lines(facts);
        int first = Array.IndexOf(lines, all[0]), kept = Array.IndexOf(lines, "…") - first;
        Assert.InRange(kept, 8, all.Length - 1);
        Assert.Equal(all.Take(kept), lines.Skip(first).Take(kept));
        Assert.EndsWith("\n…\n```\n", body);
    }

    [Fact]
    public void Each_missing_value_says_why()
    {
        var facts = Desktop() with
        {
            Machine = Desktop().Machine with { Memory = [new(16384, "DDR4"), new(16384, "DDR4")] },
            Sensors = [new(SensorId.Cpu, 60), new(SensorId.Gpu, 34)],
            State = new([], "RAM: no sensor found.\nBoard: no sensors found."),
        };

        var lines = Lines(facts);

        Assert.Contains("RAM: 32 GB DDR4, 2 modules – no temperature, no sensor found.", lines);
        Assert.Contains("Sensor chip: none found, no sensors found.", lines);
        Assert.Contains("Disk: no NVMe drive with a temperature", lines);
    }

    [Fact]
    public void Without_the_service_the_report_says_it_is_not_running()
    {
        var facts = Desktop() with { Sensors = [new(SensorId.Gpu, 34)], ServicePublishes = false, State = null };

        Assert.Contains("CPU: AMD Ryzen 7 9800X3D 8-Core Processor – no temperature, the service is not running", Lines(facts));
        Assert.Contains(Lines(facts), line => line.StartsWith("Service: stopped", StringComparison.Ordinal));
        Assert.Contains(Lines(facts with { ServiceInstalled = false, PawnIoVersion = null }), line => line == "Service: not installed, PawnIO not installed");
        // A portable copy has only a program that runs together with the strip.
        Assert.Contains(Lines(Desktop() with { ServiceInstalled = false }), line => line == "Service: not installed, the portable version reads by itself, PawnIO 2.0.1");
    }

    [Fact]
    public void An_older_service_does_not_say_why()
    {
        var facts = Desktop() with { Sensors = [new(SensorId.Gpu, 34)], State = null };

        Assert.Contains(Lines(facts), line => line.StartsWith("CPU: ", StringComparison.Ordinal) && line.EndsWith("the service is older and does not say why", StringComparison.Ordinal));
    }

    [Fact]
    public void A_notebook_with_two_graphics_shows_the_temperature_at_the_measured_one()
    {
        var facts = Desktop() with
        {
            Machine = new("Micro-Star International Co., Ltd.", "GE72 2QF", "Micro-Star International Co., Ltd.", "MS-1795", true, [new(8192, "DDR3")]),
            Gpus = ["NVIDIA GeForce RTX 5070 Laptop GPU", "Intel(R) UHD Graphics"],
            Sensors = [new(SensorId.Gpu, 45)],
        };

        var lines = Lines(facts);

        Assert.Equal("Windows 11 Pro 26H2 (26300.1000), notebook", lines[1]);
        Assert.Equal("Computer: Micro-Star International Co., Ltd. GE72 2QF", lines[2]);
        Assert.Contains("GPU: NVIDIA GeForce RTX 5070 Laptop GPU – 45.0 °C", lines);
        Assert.Contains("GPU: Intel(R) UHD Graphics", lines);
        Assert.Contains(lines, line => line.StartsWith("RAM: 8 GB DDR3, 1 module – no temperature", StringComparison.Ordinal));
    }

    [Fact]
    public void A_computer_that_is_only_its_board_is_named_once()
    {
        var facts = Desktop() with { Machine = Desktop().Machine with { Maker = "ASRock", Model = "X870 Steel Legend WiFi" } };

        Assert.DoesNotContain(Lines(facts), line => line.StartsWith("Computer: ", StringComparison.Ordinal));
        Assert.Contains("Board: ASRock X870 Steel Legend WiFi", Lines(facts));
    }

    [Fact]
    public void Known_chips_have_a_name()
    {
        Assert.Equal("Nuvoton NCT6686", PcReport.ChipName(0xD441));
        Assert.Equal("Nuvoton NCT6796D-R", PcReport.ChipName(0xD42A));
        Assert.Equal("Nuvoton NCT6798", PcReport.ChipName(0xD428));
        Assert.Equal("ITE IT8689", PcReport.ChipName(0x8689));
        Assert.Null(PcReport.ChipName(0x1234));
    }
}
