using System.Diagnostics;
using System.IO.Compression;
using CrgMonitor;

/// <summary>Replaces real files. Closing the strip and starting the program is only pretended, a real strip would be the one of the person who runs the tests.</summary>
public sealed class PortableUpdateTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("CrgMonitorPortable").FullName;
    private readonly List<string> _steps = [];

    private string Program => Path.Combine(_folder, "CrgMonitorPortable.exe");
    private string Fresh => Path.Combine(_folder, "data", "update", "new");
    private string Reader => Path.Combine(_folder, "temperatures", "CrgMonitorTemp.exe");

    public PortableUpdateTests()
    {
        foreach (var (folder, content) in (ReadOnlySpan<(string, string)>)[(_folder, "old"), (Fresh, "new")])
        {
            Directory.CreateDirectory(Path.Combine(folder, "temperatures"));
            File.WriteAllText(Path.Combine(folder, "CrgMonitorPortable.exe"), content);
            File.WriteAllText(Path.Combine(folder, "temperatures", "CrgMonitorTemp.exe"), content);
        }
        File.WriteAllText(Path.Combine(_folder, "data", "settings.ini"), "mine");
        File.WriteAllText(Path.Combine(_folder, "temperatures", "my notes.txt"), "mine");
        File.WriteAllText(Path.Combine(Fresh, "temperatures", "Added.bin"), "new");
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private bool Replace(bool closes = true, Func<string, bool>? start = null, string? program = null) => PortableUpdate.Replace(Fresh, program ?? Program, () =>
    {
        _steps.Add("close");
        return closes;
    }, started =>
    {
        Assert.Equal(program ?? Program, started);
        string content = File.ReadAllText(started);
        _steps.Add("start " + content);
        return start?.Invoke(content) ?? true;
    });

    /// <summary>Every file outside of the folder with updates.</summary>
    private string Files() => string.Join(", ", Directory.GetFiles(_folder, "*", SearchOption.AllDirectories).Where(file => !file.StartsWith(Path.GetDirectoryName(Fresh)!, StringComparison.Ordinal))
        .Order(StringComparer.Ordinal).Select(file => $"{Path.GetFileName(file)} {File.ReadAllText(file)}"));

    private const string Before = "CrgMonitorPortable.exe old, settings.ini mine, CrgMonitorTemp.exe old, my notes.txt mine";

    [Fact]
    public void The_new_files_take_the_place_of_the_old_ones_and_others_stay()
    {
        Assert.True(Replace());
        Assert.Equal(["close", "start new"], _steps);
        Assert.Equal("CrgMonitorPortable.exe new, settings.ini mine, Added.bin new, CrgMonitorTemp.exe new, my notes.txt mine", Files());
    }

    [Fact]
    public void A_program_with_another_name_keeps_it()
    {
        string renamed = Path.Combine(_folder, "crgmonitorportable (2).exe");
        File.Move(Program, renamed);
        Assert.True(Replace(program: renamed));
        Assert.Equal("new", File.ReadAllText(renamed));
        Assert.False(File.Exists(Program));
    }

    /// <summary>The strip is closed only after its files were replaced, and the reader ends a moment after it.</summary>
    [Fact]
    public void Programs_that_run_can_be_replaced()
    {
        var running = new List<Process>();
        foreach (string program in (string[])[Program, Reader])
        {
            File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), program, overwrite: true);
            running.Add(Process.Start(new ProcessStartInfo(program, "-n 30 127.0.0.1") { CreateNoWindow = true })!);
        }
        try
        {
            Assert.True(Replace());
            Assert.Equal(("new", "new"), (File.ReadAllText(Program), File.ReadAllText(Reader)));
            Assert.All(running, process => Assert.False(process.HasExited));
        }
        finally
        {
            foreach (var process in running)
            {
                process.Kill();
                process.WaitForExit();
                process.Dispose();
            }
        }
    }

    [Fact]
    public void When_the_new_program_does_not_start_the_old_files_come_back()
    {
        Assert.False(Replace(start: content => content != "new"));
        Assert.Equal(["close", "start new", "start old"], _steps);
        Assert.Equal(Before, Files());
    }

    [Fact]
    public void A_strip_that_does_not_end_keeps_its_files()
    {
        Assert.False(Replace(closes: false));
        Assert.Equal(["close"], _steps);
        Assert.Equal(Before, Files());
    }

    [Theory]
    [InlineData("CrgMonitorPortable.exe")]
    [InlineData(@"temperatures\CrgMonitorTemp.exe")]
    public void A_file_that_cannot_be_replaced_leaves_everything_as_it_was(string name)
    {
        using (new FileStream(Path.Combine(_folder, name), FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.ThrowsAny<IOException>(() => Replace());
        Assert.Empty(_steps);
        Assert.Equal(Before, Files());
    }

    [Fact]
    public void An_update_without_the_program_changes_nothing()
    {
        File.Delete(Path.Combine(Fresh, "CrgMonitorPortable.exe"));
        Assert.ThrowsAny<IOException>(() => Replace());
        Assert.Empty(_steps);
        Assert.Equal(Before, Files());
    }

    /// <summary>Also in a folder whose name the tar of Windows could not read from its command line.</summary>
    [Fact]
    public void Unpacks_a_zip_while_it_is_locked()
    {
        string folder = Directory.CreateDirectory(Path.Combine(_folder, "Žltý 狭い")).FullName, zip = Path.Combine(folder, "CrgMonitorPortable.zip"), target = Path.Combine(folder, "new");
        ZipFile.CreateFromDirectory(Fresh, zip);
        using (new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read)) PortableUpdate.Unpack(zip, target);
        Assert.Equal(["Added.bin", "CrgMonitorPortable.exe", "CrgMonitorTemp.exe"], Directory.GetFiles(target, "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("new", File.ReadAllText(Path.Combine(target, "temperatures", "CrgMonitorTemp.exe")));
    }

    [Fact]
    public void A_file_that_is_no_zip_is_reported()
    {
        string file = Path.Combine(_folder, "broken.zip");
        File.WriteAllText(file, "This is not a zip.");
        Assert.ThrowsAny<IOException>(() => PortableUpdate.Unpack(file, Path.Combine(_folder, "broken")));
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
