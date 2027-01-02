using System.Diagnostics;
using CrgMonitor;
using CrgMonitor.TempService;

/// <summary>
/// The program that reads the temperatures for a portable copy. Nothing here asks for administrator rights or touches the driver,
/// the processes that are started only end with the given code.
/// </summary>
public sealed class PortableTemperaturesTests : IDisposable
{
    private readonly (string Reader, Func<string, nint> Launch, Func<bool> HasService) _before = (PortableTemperatures.Reader, PortableTemperatures.Launch, PortableTemperatures.HasService);
    private readonly List<string> _started = [];
    private string _command = "/c exit 0";
    private bool _service;

    public PortableTemperaturesTests()
    {
        AppData.IsPortable = true;
        PortableTemperatures.Reader = Environment.ProcessPath!;
        PortableTemperatures.HasService = () => _service;
        PortableTemperatures.Launch = arguments =>
        {
            lock (_started) _started.Add(arguments);
            return _command == "" ? 0 : Native.StartProcess(Path.Combine(Environment.SystemDirectory, "cmd.exe"), _command);
        };
    }

    public void Dispose()
    {
        AppData.IsPortable = false;
        (PortableTemperatures.Reader, PortableTemperatures.Launch, PortableTemperatures.HasService) = _before;
        if (Directory.Exists(TestSetup.Folder)) Directory.Delete(TestSetup.Folder, recursive: true);
    }

    /// <summary>The name of the mutex that the last started program got.</summary>
    private string Strip => _started[^1].Split(' ')[1];

    /// <summary>True as long as the strip wants the temperatures. Another thread asks, like the other program does.</summary>
    private static bool IsWanted(string strip)
    {
        bool wanted = false;
        var other = new Thread(() =>
        {
            if (!Mutex.TryOpenExisting(strip, out var mutex)) return;
            using (mutex)
                try
                {
                    wanted = !mutex.WaitOne(0);
                    if (!wanted) mutex.ReleaseMutex();
                }
                catch (AbandonedMutexException) { mutex.ReleaseMutex(); }
        });
        other.Start();
        other.Join();
        return wanted;
    }

    /// <summary>Ticks until the started process has ended. False when the setting had to be turned off.</summary>
    private static bool Finish(PortableTemperatures temperatures)
    {
        for (int i = 0; i < 50; i++)
        {
            if (!temperatures.Tick(true)) return false;
            Thread.Sleep(20);
        }
        return true;
    }

    [Fact]
    public void Turned_on_it_starts_the_reader_once_and_turned_off_lets_it_end()
    {
        var temperatures = new PortableTemperatures();
        Assert.True(temperatures.Tick(false));
        Assert.Empty(_started);
        Assert.True(temperatures.Tick(true));
        Assert.StartsWith("--temperatures ", Assert.Single(_started));
        Assert.True(Finish(temperatures));
        Assert.Single(_started);
        string strip = Strip;
        Assert.True(IsWanted(strip));
        Assert.True(temperatures.Tick(false));
        Assert.False(IsWanted(strip));

        // The old reader may still be ending, so the next one must not wait for the same mutex.
        Assert.True(temperatures.Tick(true));
        Assert.NotEqual(strip, Strip);
        Assert.True(IsWanted(Strip));
        temperatures.Tick(false);
    }

    [Theory]
    [InlineData("/c exit 1")] // the user refused the rights
    [InlineData("/c exit 2")] // or the driver
    [InlineData("")]
    public void A_refusal_after_a_click_turns_it_off_again(string command)
    {
        _command = command;
        var temperatures = new PortableTemperatures();
        temperatures.Tick(false);
        Assert.False(Finish(temperatures));
        Assert.False(IsWanted(Strip));
        Assert.True(temperatures.Tick(false));
        Assert.Single(_started);
    }

    /// <summary>Nobody may sit at the computer when it starts, and Windows then refuses by itself.</summary>
    [Theory]
    [InlineData("/c exit 1", true)]
    [InlineData("/c exit 2", false)]
    public void A_refusal_at_the_start_asks_again_the_next_time_unless_it_was_about_the_driver(string command, bool stays)
    {
        _command = command;
        var temperatures = new PortableTemperatures();
        Assert.Equal(stays, Finish(temperatures));
        Assert.Single(_started);
        Assert.False(IsWanted(Strip));
    }

    [Fact]
    public void Turned_off_and_on_during_the_question_it_waits_for_the_answer()
    {
        _command = "/c ping -n 2 127.0.0.1 > nul & exit 1";
        var temperatures = new PortableTemperatures();
        temperatures.Tick(false);
        temperatures.Tick(true);
        Assert.True(temperatures.Tick(false));
        _command = "/c exit 0";
        Assert.True(temperatures.Tick(true));
        Assert.Single(_started);
        RunningStrip.WaitUntil(() =>
        {
            Assert.True(temperatures.Tick(true)); // the refusal belongs to the click before
            return _started.Count == 2;
        });
        Assert.True(Finish(temperatures));
        temperatures.Tick(false);
    }

    [Fact]
    public void The_service_of_an_installed_copy_is_enough()
    {
        _service = true;
        Assert.False(PortableTemperatures.IsOffered(false));
        Assert.True(PortableTemperatures.IsOffered(true)); // so that it can be turned off
        Assert.True(Finish(new PortableTemperatures()));
        Assert.Empty(_started);
    }

    [Fact]
    public void Only_a_portable_copy_with_the_reader_offers_it()
    {
        Assert.True(PortableTemperatures.IsOffered(false));
        PortableTemperatures.Reader = @"C:\does not exist.exe";
        Assert.False(PortableTemperatures.IsOffered(false));
        AppData.IsPortable = false;
        Assert.False(PortableTemperatures.IsOffered(true));
        Assert.True(new PortableTemperatures().Tick(true));
        Assert.Empty(_started);
    }

    [Theory]
    [InlineData(true, false, false, true, 0, "read")]
    [InlineData(true, false, false, false, 1, "read")]
    [InlineData(false, false, false, true, 2, "ask")]
    [InlineData(false, true, false, true, 1, "ask install")]
    [InlineData(false, true, true, true, 0, "ask install read")]
    public void Without_the_driver_it_asks_first(bool hasDriver, bool agrees, bool installs, bool reads, int code, string steps)
    {
        var done = new List<string>();
        Func<bool> Step(string name, bool result) => () =>
        {
            done.Add(name);
            return result;
        };
        Assert.Equal(code, TemperatureStart.Run(hasDriver, Step("ask", agrees), Step("install", installs), Step("read", reads)));
        Assert.Equal(steps, string.Join(' ', done));
    }

    /// <summary>Both get the same file from the author of the driver.</summary>
    [Fact]
    public void The_driver_is_the_one_of_the_installer()
    {
        string script = File.ReadAllText(Path.Combine(Repository.Folder, "installer", "CrgMonitor.iss"));
        string Defined(string name) => script.Split($"#define {name} ")[1].Split('\n')[0].Trim();
        string version = Defined("PawnIoVersion").Trim('"');
        Assert.Equal(TemperatureStart.DriverAddress, Defined("PawnIoUrl").Replace("\" + PawnIoVersion + \"", version).Trim('"'));
        Assert.Equal(TemperatureStart.DriverChecksum, Defined("PawnIoHash").Trim('"'));
    }

    [Fact]
    public void The_strip_starts_it_from_the_menu_setting_and_saves_a_refusal()
    {
        _command = "/c exit 2";
        var settings = new AppSettings { AdminTemperatures = true };
        using var taskbar = new FakeTaskbar();
        using (new RunningStrip(settings)) RunningStrip.WaitUntil(() => !settings.AdminTemperatures && File.Exists(TestSetup.Settings));
        Assert.Single(_started);
        Assert.Contains("admintemperatures=off", File.ReadAllText(TestSetup.Settings));
    }

    private static Publisher Open(string section) => new(section, new(new SilentDriver(), CpuKind.Ryzen, ""), new(new SilentDriver(), isSupported: true), new(new SilentDriver()));

    private sealed class SilentDriver : IDriverModule
    {
        public bool IsAvailable => false;
        public string? Problem => "No driver.";
        public bool Lock() => false;
        public void Unlock() { }
        public ModuleResult Execute(ReadOnlySpan<byte> function, ReadOnlySpan<ulong> input, Span<ulong> output) => ModuleResult.Unavailable;
        public void Close() { }
        public void Dispose() { }
    }

    /// <summary>The strip can end in a hurry, so the reader must notice also a mutex that nobody released.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_reader_publishes_until_the_strip_ends(bool releases)
    {
        string id = Guid.NewGuid().ToString("N"), name = @"Local\CrgMonitorTest-" + id, section = name + "-section";
        using var started = new ManualResetEventSlim();
        using var end = new ManualResetEventSlim();
        var strip = new Thread(() =>
        {
            nint mutex = Native.CreateOwnedMutex(name);
            started.Set();
            end.Wait();
            if (releases) Native.ReleaseMutex(mutex);
        });
        strip.Start();
        started.Wait();
        int code = -1;
        var reader = new Thread(() => code = StripReader.Run(name, () => Open(section), 50));
        reader.Start();
        RunningStrip.WaitUntil(() => ServiceInfo.Read(section) is (true, { Text: var text }) && text.Contains("No driver.", StringComparison.Ordinal));
        Assert.False(reader.Join(200));
        end.Set();
        Assert.True(reader.Join(5000));
        Assert.Equal(0, code);
        Assert.Equal((false, null), ServiceInfo.Read(section));
        strip.Join();
    }

    [Fact]
    public void Without_its_strip_the_reader_ends_at_once()
    {
        bool opened = false;
        Assert.Equal(0, StripReader.Run(@"Local\CrgMonitorTest-" + Guid.NewGuid().ToString("N"), () =>
        {
            opened = true;
            return Open("");
        }, 50));
        Assert.False(opened);
    }

    [Fact]
    public void A_reader_that_cannot_publish_says_so()
    {
        string name = @"Local\CrgMonitorTest-" + Guid.NewGuid().ToString("N");
        using var strip = new Mutex(true, name);
        int code = -1;
        var reader = new Thread(() => code = StripReader.Run(name, () => Open(@"No\Such\Place"), 50));
        reader.Start();
        Assert.True(reader.Join(5000));
        Assert.Equal(1, code);
    }

    /// <summary>A strip that is still running keeps the shared memory of the last reader, and the next one has to get to it.</summary>
    [Fact]
    public void Administrators_may_write_to_the_shared_memory_and_others_only_read() =>
        Assert.Equal("D:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GR;;;IU)", Publisher.Rights);

    [Fact]
    public void A_program_gets_its_folder_and_no_window()
    {
        string folder = Directory.CreateDirectory(Path.Combine(TestSetup.Folder, "Žltý kôň")).FullName;
        nint process = Native.StartProcess(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c echo x > here.txt", folder);
        RunningStrip.WaitUntil(() => Native.HasExited(process, out _));
        Native.CloseHandle(process);
        Assert.True(File.Exists(Path.Combine(folder, "here.txt")));
    }
}
