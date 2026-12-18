using System.Text;
using CrgMonitor;
using CrgMonitor.TempService;

/// <summary>The temperature service with a pretend driver. Nothing here touches the hardware.</summary>
public class ServiceTests
{
    /// <summary>Answers like the PawnIO modules and fails the test when the service asks for anything it must not do.</summary>
    private sealed class FakeDriver : IDriverModule
    {
        public ulong Cpu = Register(60);
        public ulong IntelStatus = 0x883D0800, IntelTarget = 0x00640000; // 61 degrees below 100
        public readonly Dictionary<(ulong Address, ulong Register), ulong> Memory = [];
        public readonly FakeBoard Board = new();
        /// <summary>Used instead of Board when set.</summary>
        public IBoardPorts? OtherBoard;
        public bool IsAvailable { get; set; } = true;
        public bool IsBusy, IsDisposed;
        public int Calls, Closed;

        public static ulong Register(double celsius) => (ulong)(celsius * 8) << 21;

        public string? Problem => IsAvailable ? null : "PawnIO is not installed.";

        private IBoardPorts Ports => OtherBoard ?? Board;

        public bool Lock() => IsAvailable && !IsBusy && Ports.Lock();

        public void Unlock() => Ports.Unlock();

        public ModuleResult Execute(ReadOnlySpan<byte> function, ReadOnlySpan<ulong> input, Span<ulong> output)
        {
            Assert.False(IsDisposed);
            if (!IsAvailable) return ModuleResult.Unavailable;
            if (IsBusy) return ModuleResult.Busy;
            Calls++;
            Assert.Equal(0, function[^1]);
            string name = Encoding.ASCII.GetString(function[..^1]);
            // The modules refuse a call with a different number of values.
            Assert.Equal(name switch
            {
                "ioctl_read_smn" or "ioctl_read_smu" or "ioctl_read_msr" or "ioctl_pio_inb" => (1, 1),
                "ioctl_read_miscctl" => (2, 1),
                "ioctl_select_slot" => (1, 0),
                "ioctl_find_bars" => (0, 0),
                "ioctl_pio_outb" => (2, 0),
                _ => (5, input[3] == 3 ? 2 : 1),
            }, (input.Length, output.Length));
            switch (name)
            {
                case "ioctl_read_smn":
                    Assert.Equal(0x59800ul, input[0]);
                    output[0] = Cpu;
                    return ModuleResult.Ok;
                case "ioctl_read_miscctl":
                    Assert.Equal([0ul, 0xA4ul], input);
                    output[0] = Cpu;
                    return ModuleResult.Ok;
                case "ioctl_read_smu":
                    Assert.Equal(0xD8200CA4ul, input[0]);
                    output[0] = Cpu;
                    return ModuleResult.Ok;
                case "ioctl_read_msr":
                    Assert.True(input[0] is 0x1B1 or 0x1A2);
                    output[0] = input[0] == 0x1B1 ? IntelStatus : IntelTarget;
                    return ModuleResult.Ok;
                case "ioctl_smbus_xfer":
                    Assert.Equal(1ul, input[1]); // reading, never writing
                    Assert.True(input[0] is >= 0x18 and <= 0x1F or >= 0x50 and <= 0x57);
                    Assert.Equal(input[0] < 0x50 || input[2] is 0x00 or 0x31 ? 3ul : 2ul, input[3]); // words and bytes
                    if (!Memory.TryGetValue((input[0], input[2]), out ulong value)) return ModuleResult.Unavailable;
                    output[0] = value;
                    return ModuleResult.Ok;
                case "ioctl_select_slot": return Result(Ports.SelectSlot((int)input[0]));
                case "ioctl_find_bars": return Result(Ports.AllowChipPorts());
                case "ioctl_pio_outb": return Result(Ports.Write((ushort)input[0], (byte)input[1]));
                case "ioctl_pio_inb":
                    output[0] = Ports.Read((ushort)input[0]) ?? 0;
                    return ModuleResult.Ok;
            }
            Assert.Fail("Unexpected function.");
            return default;
        }

        public void AddMemory(ulong address, double celsius)
        {
            Memory[(address, 0x00)] = 0x1851;
            Memory[(address, 0x05)] = 2;
            Memory[(address, 0x1A)] = 0;
            Memory[(address, 0x31)] = (ulong)(celsius * 4) << 2;
        }

        public void Close() => Closed++;

        public void Dispose() => IsDisposed = true;

        private static ModuleResult Result(bool ok) => ok ? ModuleResult.Ok : ModuleResult.Unavailable;
    }

    private static string NewSection() => @"Local\CrgMonitorTest-" + Guid.NewGuid().ToString("N");

    [Fact]
    public void Temperatures_travel_from_the_driver_through_the_service_to_the_strip()
    {
        FakeDriver cpu = new(), ram = new(), board = new();
        ram.AddMemory(0x51, 41);
        ram.AddMemory(0x53, 43);
        board.Board.Set(0, 28.5);
        board.Board.Registers[0x1A0] = 0x0B;
        string section = NewSection();
        using var stop = new ManualResetEvent(false);
        using var publisher = new Publisher(section, new(cpu, CpuKind.Ryzen, ""), new(ram, isSupported: true), new(board));
        var service = new Thread(() => publisher.Run(stop, 20));
        service.Start();

        Snapshot? last = null;
        using (new Sampler(50, snapshot => last = snapshot, section))
        {
            double? Shown(string id) => last?.Temperature(id);
            RunningStrip.WaitUntil(() => Shown(SensorId.Cpu) == 60 && Shown(SensorId.Ram) == 43 && Shown(SensorId.Slot(2)) == 41 && Shown(SensorId.Board(1)) == 28.5);
            Assert.Equal("Thermistor 0", last!.Sensors.Single(sensor => sensor.Id == SensorId.Board(1)).Detail);

            cpu.Cpu = FakeDriver.Register(75);
            RunningStrip.WaitUntil(() => Shown(SensorId.Cpu) == 75);

            // After sleep everything is opened again.
            int closed = cpu.Closed;
            publisher.ReopenSensors();
            RunningStrip.WaitUntil(() => cpu.Closed > closed && ram.Closed > 0 && board.Closed > 0);
            RunningStrip.WaitUntil(() => Shown(SensorId.Cpu) == 75 && Shown(SensorId.Ram) == 43);

            // A stopped service leaves no values, not even for the five seconds after which they would be too old.
            stop.Set();
            Assert.True(service.Join(5000));
            RunningStrip.WaitUntil(() => Shown(SensorId.Cpu) is null && Shown(SensorId.Ram) is null && Shown(SensorId.Board(1)) is null, seconds: 2);
        }
    }

    [Fact]
    public void The_service_tells_which_chip_it_found_and_what_does_not_work()
    {
        FakeDriver cpu = new(), ram = new(), board = new();
        string section = NewSection();
        using var stop = new ManualResetEvent(false);
        var publisher = new Publisher(section, new(cpu, CpuKind.Ryzen, ""), new(ram, isSupported: true), new(board));
        var service = new Thread(() => publisher.Run(stop, 20));
        service.Start();
        try
        {
            RunningStrip.WaitUntil(() => ServiceInfo.Read(section) is (true, { } state) && state.ChipIds.SequenceEqual([0xD441]) && state.Text.StartsWith("RAM: ", StringComparison.Ordinal));
            Assert.DoesNotContain("CPU: ", ServiceInfo.Read(section).State!.Text);
        }
        finally
        {
            stop.Set();
            Assert.True(service.Join(5000));
            publisher.Dispose();
        }
        Assert.Equal((false, null), ServiceInfo.Read(section));
    }

    [Fact]
    public void The_shared_memory_exists_only_while_the_service_runs_and_drivers_are_closed_with_it()
    {
        FakeDriver cpu = new(), ram = new(), board = new();
        string section = NewSection();
        new Publisher(section, new(cpu, CpuKind.Ryzen, ""), new(ram, true), new(board)).Dispose();
        Assert.True(cpu.IsDisposed && ram.IsDisposed && board.IsDisposed);
        Assert.Equal(0, Native.OpenFileMappingW(4, false, section));
    }

    [Fact]
    public void Without_a_place_to_write_the_service_ends_and_closes_the_drivers()
    {
        var driver = new FakeDriver();
        Assert.Throws<InvalidOperationException>(() => new Publisher(@"No\Such\Place", new(driver, CpuKind.Ryzen, ""), new(new FakeDriver(), true), new(new FakeDriver())));
        Assert.True(driver.IsDisposed);
    }

    [Fact]
    public void The_cpu_keeps_its_value_for_five_seconds_while_the_bus_is_busy()
    {
        var driver = new FakeDriver();
        using var sensor = new CpuSensor(driver, CpuKind.Ryzen, "");
        Assert.Equal(60, sensor.Read(1000));
        driver.IsBusy = true;
        Assert.Equal(60, sensor.Read(6000));
        Assert.Null(sensor.Read(6001));
        driver.IsBusy = false;
        Assert.Equal(60, sensor.Read(7000));
    }

    [Fact]
    public void A_failed_cpu_reading_shows_nothing_and_opens_the_driver_again()
    {
        var driver = new FakeDriver();
        using var sensor = new CpuSensor(driver, CpuKind.Ryzen, "");
        sensor.Read(0);
        driver.IsAvailable = false;
        Assert.Null(sensor.Read(1000));
        Assert.Equal(1, driver.Closed);
        Assert.Equal("PawnIO is not installed.", sensor.Problem);
        driver.IsAvailable = true;
        Assert.Equal(60, sensor.Read(2000));
        driver.Cpu = 0;
        Assert.Null(sensor.Read(3000));
        Assert.Contains("impossible", sensor.Problem);
    }

    [Fact]
    public void Older_ryzens_are_corrected() =>
        Assert.Equal(50, new CpuSensor(new FakeDriver(), CpuKind.Ryzen, "AMD Ryzen 7 2700X Eight-Core Processor").Read(0));

    [Fact]
    public void Intel_processors_tell_their_distance_from_the_limit()
    {
        var driver = new FakeDriver();
        using var sensor = new CpuSensor(driver, CpuKind.Intel, "");
        Assert.Equal(39, sensor.Read(0));
        driver.IntelTarget = 0x00690000; // this one slows down at 105
        Assert.Equal(44, sensor.Read(1000));
        driver.IntelStatus = 0; // a virtual computer
        Assert.Null(sensor.Read(2000));
        Assert.Contains("impossible", sensor.Problem);
    }

    [Theory]
    [InlineData(CpuKind.OlderAmd, 60.0)]
    [InlineData(CpuKind.Fx, 60.0)]
    [InlineData(CpuKind.LateApu, null)]
    internal void Amd_processors_before_ryzen_have_their_own_registers(CpuKind kind, double? shifted)
    {
        var driver = new FakeDriver();
        using var sensor = new CpuSensor(driver, kind, "");
        Assert.Equal(60, sensor.Read(0));
        driver.Cpu = FakeDriver.Register(60 + 49) | 3u << 16;
        Assert.Equal(shifted, sensor.Read(1000));
    }

    [Fact]
    public void Other_processors_are_left_alone()
    {
        var driver = new FakeDriver();
        using var cpu = new CpuSensor(driver, CpuKind.Unsupported, "");
        using var ram = new RamSensor(driver, isSupported: false);
        Assert.Null(cpu.Read(0));
        Assert.Null(ram.Read(0));
        Assert.Equal(0, driver.Calls);
        Assert.Contains("not supported", cpu.Problem);
        Assert.Contains("AMD or Intel", ram.Problem);
    }

    [Fact]
    public void Every_computer_gets_a_module_that_is_installed_with_the_service()
    {
        string[] files =
        [
            .. Enum.GetValues<CpuKind>().Select(kind => Use(CpuSensor.NewModule(kind))),
            Use(RamSensor.NewModule(CpuVendor.Amd)), Use(RamSensor.NewModule(CpuVendor.Intel)), Use(BoardSensor.NewModule()),
        ];
        Assert.Equal(["AMDFamily17.bin", "AMDFamily17.bin", "AMDFamily10.bin", "AMDFamily10.bin", "AMDFamily10.bin", "IntelMSR.bin", "SmbusPIIX4.bin", "SmbusI801.bin", "LpcIO.bin"], files);
        Assert.All(files, file => Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, file)), file));

        static string Use(PawnIoModule module)
        {
            using (module) return module.FileName;
        }
    }

    [Fact]
    public void Older_memory_has_its_sensor_at_another_address()
    {
        var driver = new FakeDriver();
        driver.Memory[(0x52, 0)] = 0x1123;
        driver.Memory[(0x52, 2)] = 0x0C;
        driver.Memory[(0x52, 14)] = 0x80;
        (driver.Memory[(0x1A, 0)], driver.Memory[(0x1A, 1)], driver.Memory[(0x1A, 6)]) = (0xEF00, 0x0000, 0x851C);
        driver.Memory[(0x1A, 5)] = 0x88C2; // 40.5 °C with the high byte first
        using var sensor = new RamSensor(driver, isSupported: true);
        Assert.Equal(40.5, sensor.Read(0));
        Assert.Equal(40.5, sensor.Modules.BySlot![2]);
    }

    [Fact]
    public void The_second_chip_of_a_board_has_its_own_driver()
    {
        FakeSuperIo.Chip first = new FakeSuperIo.Chip(0x8688, 0x0A40).Signed().Set(0x29, 31), second = new FakeSuperIo.Chip(0x8733, 0x0A60) { IsOpen = true }.Signed().Set(0x29, 41);
        FakeDriver access = new() { OtherBoard = new FakeSuperIo(first, second) }, other = new() { OtherBoard = new FakeSuperIo(first, second) };
        var sensor = new BoardSensor(access, other);
        var values = sensor.Read(0)!;
        Assert.Equal((31.0, 41.0), (values[0], values[6]));
        Assert.Equal([0x8688, 0x8733], sensor.ChipIds);
        sensor.Reset();
        Assert.Equal((1, 1), (access.Closed, other.Closed));
        sensor.Dispose();
        Assert.True(access.IsDisposed && other.IsDisposed);
    }

    [Fact]
    public void Memory_waits_for_a_driver_that_is_installed_later()
    {
        var driver = new FakeDriver { IsAvailable = false };
        driver.AddMemory(0x50, 40);
        using var sensor = new RamSensor(driver, isSupported: true);
        for (long now = 0; now < 3_600_000; now += 1000) Assert.Null(sensor.Read(now));
        driver.IsAvailable = true;
        Assert.Equal(40, sensor.Read(3_600_000));
    }

    [Fact]
    public void After_a_long_outage_the_drivers_are_opened_again()
    {
        FakeDriver memory = new(), board = new();
        memory.AddMemory(0x50, 40);
        board.Board.Set(3, 35);
        using var ram = new RamSensor(memory, isSupported: true);
        using var other = new BoardSensor(board);
        Assert.Equal(40, ram.Read(0));
        Assert.Equal(35, other.Read(0)![3]);
        memory.Memory.Clear();
        board.IsBusy = true;
        for (long now = 1000; now <= 200_000; now += 1000) (_, _) = (ram.Read(now), other.Read(now));
        Assert.Equal((1, 1), (memory.Closed, board.Closed));
        Assert.Null(ram.Read(200_000));
        Assert.Null(other.Read(200_000));
        memory.AddMemory(0x50, 42);
        board.IsBusy = false;
        Assert.Equal(42, ram.Read(400_000));
        Assert.Equal(35, other.Read(400_000)![3]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_the_driver_a_module_says_why_and_does_not_search_for_it_every_time(bool shared)
    {
        using var module = new PawnIoModule("AMDFamily17.bin", shared ? @"Local\CrgMonitorTest-" + Guid.NewGuid() : null, folder: "No such folder");
        Assert.False(module.IsAvailable);
        Assert.Equal("PawnIO is not installed.", module.Problem);
        Assert.False(module.Lock());
        Assert.Equal(ModuleResult.Unavailable, module.Execute("ioctl_read_smn\0"u8, [0], new ulong[1]));
    }

    [Fact]
    public void A_module_file_that_cannot_be_read_takes_away_only_its_own_sensor()
    {
        // For example an antivirus took it away. The other modules and the service must keep working.
        using var module = new PawnIoModule("No such module.bin", null, folder: "No such folder");
        Assert.False(module.IsAvailable);
        Assert.Equal("Module No such module.bin cannot be read.", module.Problem);
        Assert.Equal(ModuleResult.Unavailable, module.Execute("ioctl_read_smn\0"u8, [0], new ulong[1]));
    }

    [Theory]
    [InlineData("AMD", 0x00B40F40, 0x00, CpuKind.Ryzen)]          // Ryzen 9000
    [InlineData("AMD", 0x00A60F12, 0x00, CpuKind.Ryzen)]          // Ryzen 7000
    [InlineData("AMD", 0x00800F82, 0x00, CpuKind.Ryzen)]          // Ryzen 2000
    [InlineData("AMD", 0x00600F20, 0x00, CpuKind.Fx)]             // FX-8350
    [InlineData("AMD", 0x00610F01, 0x00, CpuKind.OlderAmd)]       // A10-5800K
    [InlineData("AMD", 0x00630F01, 0x00, CpuKind.OlderAmd)]       // A10-7850K
    [InlineData("AMD", 0x00660F01, 0x00, CpuKind.LateApu)]        // A10-9600P
    [InlineData("AMD", 0x00670F00, 0x00, CpuKind.LateApu)]        // A6-9225
    [InlineData("AMD", 0x00700F01, 0x00, CpuKind.OlderAmd)]       // Athlon 5350
    [InlineData("AMD", 0x00100F43, 0x00, CpuKind.Unsupported)]    // Phenom II
    [InlineData("Intel", 0x000206A7, 0x77, CpuKind.Intel)]        // Core i5-2500K
    [InlineData("Intel", 0x000B0671, 0x4F, CpuKind.Intel)]        // Core i9-13900K
    [InlineData("Intel", 0x000106E5, 0x07, CpuKind.Unsupported)]  // Core i7-870 has sensors only in its cores
    [InlineData("Other", 0x000006F0, 0x7F, CpuKind.Unsupported)]
    internal void Chooses_how_to_read_a_processor(string vendor, int signature, int thermal, CpuKind kind) =>
        Assert.Equal(kind, Processor.KindOf(Enum.Parse<CpuVendor>(vendor, ignoreCase: true), signature, thermal));

    [Fact]
    public void Knows_the_processor_of_this_computer()
    {
        Assert.NotEqual("", Processor.Name);
        // Some Xeons call themselves INTEL(R) XEON(R).
        bool IsNamed(string maker) => Processor.Name.Contains(maker, StringComparison.OrdinalIgnoreCase);
        Assert.True(IsNamed("AMD") == (Processor.Vendor == CpuVendor.Amd) && IsNamed("Intel") == (Processor.Vendor == CpuVendor.Intel), $"{Processor.Name}: {Processor.Vendor}");
        if (Processor.Name.Contains("Ryzen") || Processor.Name.Contains("EPYC")) Assert.Equal(CpuKind.Ryzen, Processor.Kind);
    }
}
