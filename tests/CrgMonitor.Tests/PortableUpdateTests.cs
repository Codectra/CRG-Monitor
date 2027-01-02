using System.Diagnostics;
using CrgMonitor;

/// <summary>Replaces real files. Closing the strip and starting the program is only pretended, a real strip would be the one of the person who runs the tests.</summary>
public sealed class PortableUpdateTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("CrgMonitorPortable").FullName;
    private readonly List<string> _steps = [];

    private string Program => Path.Combine(_folder, "CrgMonitorPortable.exe");
    private string Downloaded => Path.Combine(_folder, "data", "update", "CrgMonitorPortable.exe");

    public PortableUpdateTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Downloaded)!);
        File.WriteAllText(Program, "old");
        File.WriteAllText(Downloaded, "new");
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private bool Replace(bool closes = true, Func<string, bool>? start = null)
    {
        // The check of the downloaded file still holds it open.
        using var locked = new FileStream(Downloaded, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return PortableUpdate.Replace(Downloaded, Program, () =>
        {
            _steps.Add("close");
            return closes;
        }, program =>
        {
            Assert.Equal(Program, program);
            string content = Read(program);
            _steps.Add("start " + content);
            return start?.Invoke(content) ?? true;
        });
    }

    private static string Read(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    [Fact]
    public void The_new_program_takes_the_place_of_the_old_one()
    {
        Assert.True(Replace());
        Assert.Equal(["close", "start new"], _steps);
        Assert.Equal("new", File.ReadAllText(Program));
        Assert.Equal(["CrgMonitorPortable.exe", "data"], Directory.GetFileSystemEntries(_folder).Select(Path.GetFileName)); // the rest is in the folder that the next check removes
    }

    [Fact]
    public void A_program_that_runs_can_be_replaced()
    {
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), Program, overwrite: true);
        using var running = Process.Start(new ProcessStartInfo(Program, "-n 30 127.0.0.1") { CreateNoWindow = true })!;
        try
        {
            Assert.True(Replace());
            Assert.Equal("new", File.ReadAllText(Program));
            Assert.False(running.HasExited);
        }
        finally
        {
            running.Kill();
            running.WaitForExit();
        }
    }

    [Fact]
    public void When_the_new_program_does_not_start_the_old_one_comes_back()
    {
        Assert.False(Replace(start: content => content != "new"));
        Assert.Equal(["close", "start new", "start old"], _steps);
        Assert.Equal("old", File.ReadAllText(Program));
    }

    [Fact]
    public void A_strip_that_does_not_end_keeps_its_program()
    {
        Assert.False(Replace(closes: false));
        Assert.Equal(["close"], _steps);
        Assert.Equal("old", File.ReadAllText(Program));
    }

    [Fact]
    public void A_program_that_cannot_be_replaced_goes_on_running()
    {
        using (new FileStream(Program, FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.ThrowsAny<IOException>(() => Replace());
        Assert.Empty(_steps);
        Assert.Equal("old", File.ReadAllText(Program));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Waits_until_the_strip_has_really_ended(bool ends)
    {
        string name = @"Local\CrgMonitorTest-" + Guid.NewGuid().ToString("N");
        using var started = new ManualResetEventSlim();
        using var end = new ManualResetEventSlim();
        var strip = new Thread(() =>
        {
            using var instance = new Mutex(true, name);
            started.Set();
            end.Wait();
        });
        strip.Start();
        started.Wait();
        if (ends) end.Set();
        Assert.Equal(ends, PortableUpdate.WaitForEnd(name, ends ? 10_000 : 100));
        end.Set();
        strip.Join();
        using var next = new Mutex(true, name, out bool first);
        Assert.True(first); // the new strip can start
    }
}
