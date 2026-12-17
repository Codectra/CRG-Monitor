using CrgMonitor;

/// <summary>Measures the computer on which the tests run.</summary>
public class SamplerTests
{
    [Fact]
    public void Measures_plausible_values_also_after_a_reset()
    {
        string errors = File.Exists(TestSetup.ErrorLog) ? File.ReadAllText(TestSetup.ErrorLog) : "";
        var snapshots = new List<Snapshot>();
        using (var sampler = new Sampler(50, snapshot => { lock (snapshots) snapshots.Add(snapshot); }, section: @"Local\CrgMonitorTest-nothing"))
        {
            int Count() { lock (snapshots) return snapshots.Count; }
            RunningStrip.WaitUntil(() => Count() >= 3);
            sampler.RequestReset();
            int before = Count();
            RunningStrip.WaitUntil(() => Count() >= before + 5);
        }
        Assert.All(snapshots, snapshot =>
        {
            Assert.InRange(snapshot.CpuLoad!.Value, 0, 100);
            Assert.InRange(snapshot.RamLoad!.Value, 1, 100);
            Assert.True(snapshot.GpuLoad is null or (>= 0 and <= 100));
            Assert.All(snapshot.Sensors, sensor => Assert.InRange(sensor.Celsius, 1, 150));
            Assert.Null(snapshot.Temperature(SensorId.Cpu)); // only the service knows it
        });
        Assert.Equal(errors, File.Exists(TestSetup.ErrorLog) ? File.ReadAllText(TestSetup.ErrorLog) : "");
    }

    [Fact]
    public void After_a_change_of_the_interval_the_next_values_come_after_the_new_one()
    {
        int count = 0;
        using var sampler = new Sampler(60_000, _ => count++, section: @"Local\CrgMonitorTest-nothing");
        RunningStrip.WaitUntil(() => count == 1);
        sampler.IntervalMs = 500;
        Thread.Sleep(250);
        Assert.Equal(1, count); // loads measured over a few milliseconds would be nonsense
        RunningStrip.WaitUntil(() => count == 2, seconds: 3);
    }

    [Fact]
    public void A_stopped_sampler_is_silent()
    {
        int count = 0;
        var sampler = new Sampler(10, _ => count++, section: @"Local\CrgMonitorTest-nothing");
        RunningStrip.WaitUntil(() => count > 0);
        sampler.Dispose();
        int last = count;
        Thread.Sleep(100);
        Assert.Equal(last, count);
    }
}
