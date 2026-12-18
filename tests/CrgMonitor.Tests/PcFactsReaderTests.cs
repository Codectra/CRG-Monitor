using CrgMonitor;

/// <summary>Reads the real computer that runs the tests. Only reads, and needs no admin rights.</summary>
public class PcFactsReaderTests
{
    private static readonly Snapshot Nothing = new(null, null, null, []);

    private static string NewSection() => @"Local\CrgMonitorTest-" + Guid.NewGuid().ToString("N");

    [Fact]
    public void The_facts_of_this_computer_can_be_read_without_admin_rights()
    {
        var facts = PcFactsReader.Read(Nothing, NewSection());

        Assert.StartsWith("Windows ", facts.Windows);
        Assert.Equal(Update.CurrentVersionText, facts.AppVersion);
        Assert.False(facts.ServicePublishes);
        Assert.Null(facts.State);
    }

    [Fact]
    public void The_report_never_holds_the_name_of_the_computer_or_the_user()
    {
        string report = PcReport.Build(PcFactsReader.Read(Nothing, NewSection()));

        Assert.DoesNotContain(Environment.MachineName, report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.UserName, report, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_graphics_the_strip_measures_comes_first()
    {
        string[] names = ["NVIDIA GeForce RTX 4060 Laptop GPU", "Intel(R) UHD Graphics"];
        Assert.Equal(["Intel(R) UHD Graphics", "NVIDIA GeForce RTX 4060 Laptop GPU"], PcFactsReader.MeasuredFirst(names, "Intel(R) UHD Graphics"));
        Assert.Equal(names, PcFactsReader.MeasuredFirst(names, null));
        Assert.Equal(names, PcFactsReader.MeasuredFirst(names, "A graphics that is gone"));
    }

    [Fact]
    public void The_measured_graphics_has_the_name_the_report_lists()
    {
        using var probe = new GpuProbe();
        string? measured = probe.Read().Name;
        string[] names = GpuProbe.Names();
        if (names.Length == 0) Assert.Null(measured);
        else Assert.Contains(measured, names);
    }
}
