using System.Text;
using CrgMonitor;
using CrgMonitor.TempService;

/// <summary>The temperature service with a pretend driver. Nothing here touches the hardware.</summary>
public class ServiceTests
{
    /// <summary>Answers like the three PawnIO modules and fails the test when the service asks for anything it must not do.</summary>
    private sealed class FakeDriver : IDriverModule
    {
        public ulong Cpu = Register(60);
        public readonly Dictionary<(ulong Address, ulong Register), ulong> Memory = [];
        public readonly FakeBoard Board = new();
        public bool IsAvailable { get; set; } = true;
        public bool IsBusy, IsDisposed;
        public int Calls, Closed;

        public static ulong Register(double celsius) => (ulong)(celsius * 8) << 21;

        public string? Problem => IsAvailable ? null : "PawnIO is not installed.";

        public bool Lock() => IsAvailable && !IsBusy && Board.Lock();

        public void Unlock() => Board.Unlock();

        public ModuleResult Execute(ReadOnlySpan<byte> function, ReadOnlySpan<ulong> input, Span<ulong> output)
        {
            Assert.False(IsDisposed);
            if (!IsAvailable) return ModuleResult.Unavailable;
            if (IsBusy) return ModuleResult.Busy;
            Calls++;
            Assert.Equal(0, function[^1]);
            switch (Encoding.ASCII.GetString(function[..^1]))
            {
                case "ioctl_read_smn":
                    Assert.Equal(0x59800ul, input[0]);
                    output[0] = Cpu;
                    return ModuleResult.Ok;
                case "ioctl_smbus_xfer":
                    Assert.Equal(1ul, input[1]); // reading, never writing
                    Assert.InRange(input[0], 0x50ul, 0x57ul);
                    if (!Memory.TryGetValue((input[0], input[2]), out ulong value)) return ModuleResult.Unavailable;
                    output[0] = value;
                    return ModuleResult.Ok;
                case "ioctl_select_slot": return Result(Board.SelectSlot((int)input[0]));
                case "ioctl_find_bars": return Result(Board.AllowChipPorts());
                case "ioctl_pio_outb": return Result(Board.Write((ushort)input[0], (byte)input[1]));
                case "ioctl_pio_inb":
                    output[0] = Board.Read((ushort)input[0]) ?? 0;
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
        using var publisher = new Publisher(section, new(cpu, isRyzen: true, ""), new(ram, isAmd: true), new(board));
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
    public void The_shared_memory_exists_only_while_the_service_runs_and_drivers_are_closed_with_it()
    {
        FakeDriver cpu = new(), ram = new(), board = new();
        string section = NewSection();
        new Publisher(section, new(cpu, true, ""), new(ram, true), new(board)).Dispose();
        Assert.True(cpu.IsDisposed && ram.IsDisposed && board.IsDisposed);
        Assert.Equal(0, Native.OpenFileMappingW(4, false, section));
    }

    [Fact]
    public void Without_a_place_to_write_the_service_ends_and_closes_the_drivers()
    {
        var driver = new FakeDriver();
        Assert.Throws<InvalidOperationException>(() => new Publisher(@"No\Such\Place", new(driver, true, ""), new(new FakeDriver(), true), new(new FakeDriver())));
        Assert.True(driver.IsDisposed);
    }

    [Fact]
    public void The_cpu_keeps_its_value_for_five_seconds_while_the_bus_is_busy()
    {
        var driver = new FakeDriver();
        using var sensor = new CpuSensor(driver, isRyzen: true, "");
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
        using var sensor = new CpuSensor(driver, isRyzen: true, "");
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
        Assert.Equal(50, new CpuSensor(new FakeDriver(), isRyzen: true, "AMD Ryzen 7 2700X Eight-Core Processor").Read(0));

    [Fact]
    public void Other_processors_are_left_alone()
    {
        var driver = new FakeDriver();
        using var cpu = new CpuSensor(driver, isRyzen: false, "");
        using var ram = new RamSensor(driver, isAmd: false);
        Assert.Null(cpu.Read(0));
        Assert.Null(ram.Read(0));
        Assert.Equal(0, driver.Calls);
        Assert.Contains("not an AMD Ryzen", cpu.Problem);
        Assert.Contains("AMD processor", ram.Problem);
    }

    [Fact]
    public void Memory_waits_for_a_driver_that_is_installed_later()
    {
        var driver = new FakeDriver { IsAvailable = false };
        driver.AddMemory(0x50, 40);
        using var sensor = new RamSensor(driver, isAmd: true);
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
        using var ram = new RamSensor(memory, isAmd: true);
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

    [Fact]
    public void Without_the_driver_a_module_says_why_and_does_not_search_for_it_every_time()
    {
        using var module = new PawnIoModule("AMDFamily17.bin", @"Local\CrgMonitorTest-" + Guid.NewGuid(), folder: "No such folder");
        Assert.False(module.IsAvailable);
        Assert.Equal("PawnIO is not installed.", module.Problem);
        Assert.False(module.Lock());
        Assert.Equal(ModuleResult.Unavailable, module.Execute("ioctl_read_smn\0"u8, [0], new ulong[1]));
    }

    [Theory]
    [InlineData(0x00A60F12, 0x19)] // Ryzen 7000
    [InlineData(0x00B40F40, 0x1A)] // Ryzen 9000
    [InlineData(0x00800F82, 0x17)] // Ryzen 2000
    [InlineData(0x00600F20, 0x15)] // FX
    public void Recognizes_the_family_of_a_processor(int signature, int family) => Assert.Equal(family, Processor.Family(signature));

    [Fact]
    public void Knows_the_processor_of_this_computer()
    {
        Assert.NotEqual("", Processor.Name);
        Assert.True(Processor.IsAmd || !Processor.IsRyzen);
        Assert.Equal(Processor.Name.StartsWith("AMD"), Processor.IsAmd);
    }
}
