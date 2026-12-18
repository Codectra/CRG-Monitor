using CrgMonitor;

/// <summary>Reads the real computer that runs the tests. Only reads, and needs no admin rights.</summary>
public class PcFactsReaderTests
{
    private static string NewSection() => @"Local\CrgMonitorTest-" + Guid.NewGuid().ToString("N");

    [Fact]
    public void The_facts_of_this_computer_can_be_read_without_admin_rights()
    {
        var facts = PcFactsReader.Read([], NewSection());

        Assert.StartsWith("Windows ", facts.Windows);
        Assert.Equal(Update.CurrentVersionText, facts.AppVersion);
        Assert.False(facts.ServicePublishes);
        Assert.Null(facts.State);
    }

    [Fact]
    public void The_report_never_holds_the_name_of_the_computer_or_the_user()
    {
        string report = PcReport.Build(PcFactsReader.Read([], NewSection()));

        Assert.DoesNotContain(Environment.MachineName, report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.UserName, report, StringComparison.OrdinalIgnoreCase);
    }
}
