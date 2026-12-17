public class RamSensorsTests
{
    private const int HubType = 0x1851, HasSensor = 0x02, SensorOn = 0x00;

    /// <summary>A pretend memory bus: registers by module address. Counts every access.</summary>
    private sealed class Bus
    {
        public readonly Dictionary<(byte Address, byte Register), int> Registers = [];
        public int Reads;

        public void Add(byte address, double celsius, int type = HubType, int capability = HasSensor, int config = SensorOn)
        {
            Registers[(address, 0x00)] = type;
            Registers[(address, 0x05)] = capability;
            Registers[(address, 0x1A)] = config;
            Heat(address, celsius);
        }

        public void Heat(byte address, double celsius) => Registers[(address, 0x31)] = (int)(celsius * 4) << 2;

        public int? Read(byte address, byte register, bool word)
        {
            Reads++;
            return Registers.TryGetValue((address, register), out int value) ? value : null;
        }
    }

    [Fact]
    public void Shows_the_hottest_module()
    {
        var bus = new Bus();
        bus.Add(0x51, 41.25);
        bus.Add(0x53, 44.5);
        var sensors = new RamSensors(bus.Read);
        Assert.Equal(44.5, sensors.Update(0));
        Assert.Equal([0x51, 0x53], sensors.Addresses);
        Assert.Equal([null, 41.25, null, 44.5, null, null, null, null], sensors.BySlot);
    }

    [Fact]
    public void Reads_the_bus_only_once_in_ten_seconds()
    {
        var bus = new Bus();
        bus.Add(0x51, 40);
        var sensors = new RamSensors(bus.Read);
        sensors.Update(0);
        bus.Heat(0x51, 50);
        int reads = bus.Reads;
        Assert.Equal(40, sensors.Update(9_999));
        Assert.Equal(reads, bus.Reads);
        Assert.Equal(50, sensors.Update(10_000));
        Assert.Equal(reads + 1, bus.Reads);
    }

    [Theory]
    [InlineData(0x1151, HasSensor, SensorOn)] // another kind of chip, for example DDR4
    [InlineData(HubType, 0x00, SensorOn)]     // a hub without a sensor
    [InlineData(HubType, HasSensor, 0x01)]    // a sensor that is switched off stays off
    public void Ignores_modules_without_a_working_sensor(int type, int capability, int config)
    {
        var bus = new Bus();
        bus.Add(0x51, 40, type, capability, config);
        Assert.Null(new RamSensors(bus.Read).Update(0));
    }

    [Fact]
    public void Keeps_the_last_value_through_a_short_outage_only()
    {
        var bus = new Bus();
        bus.Add(0x51, 40);
        var sensors = new RamSensors(bus.Read);
        sensors.Update(0);
        bus.Registers.Remove((0x51, 0x31));
        Assert.Equal(40, sensors.Update(10_000));
        Assert.Equal(40, sensors.Update(60_000));
        Assert.Null(sensors.Update(70_000));
        bus.Heat(0x51, 45);
        Assert.Equal(45, sensors.Update(80_000));
    }

    [Fact]
    public void A_zero_reading_is_not_a_temperature()
    {
        var bus = new Bus();
        bus.Add(0x51, 40);
        var sensors = new RamSensors(bus.Read);
        sensors.Update(0);
        bus.Registers[(0x51, 0x31)] = 0; // some chips answer this while another program reads their other page
        Assert.Equal(40, sensors.Update(10_000));
    }

    [Fact]
    public void Gives_up_searching_after_five_attempts_until_reset()
    {
        var bus = new Bus();
        var sensors = new RamSensors(bus.Read);
        for (long now = 0; now <= 3_600_000; now += 1000) Assert.Null(sensors.Update(now));
        Assert.Equal(5 * 8, bus.Reads);

        bus.Add(0x51, 40);
        Assert.Null(sensors.Update(3_700_000));
        sensors.Reset();
        Assert.Equal(40, sensors.Update(3_700_000));
    }

    [Fact]
    public void A_module_missed_by_the_first_search_is_found_by_a_later_one()
    {
        var bus = new Bus();
        bus.Add(0x51, 40);
        var sensors = new RamSensors(bus.Read);
        Assert.Equal(40, sensors.Update(0));
        bus.Add(0x53, 45); // another program was using the bus before
        Assert.Equal(40, sensors.Update(50_000));
        Assert.Equal(45, sensors.Update(60_000));
        Assert.Equal([0x51, 0x53], sensors.Addresses);
    }

    [Fact]
    public void Searching_ends_also_when_some_modules_were_found()
    {
        var bus = new Bus();
        bus.Add(0x51, 40);
        var sensors = new RamSensors(bus.Read);
        for (long now = 0; now <= 600_000; now += 1000) sensors.Update(now);
        int reads = bus.Reads;
        sensors.Update(700_000);
        Assert.Equal(reads + 1, bus.Reads);
    }

    [Fact]
    public void Finds_a_module_that_answers_later()
    {
        var bus = new Bus();
        var sensors = new RamSensors(bus.Read);
        Assert.Null(sensors.Update(0));
        bus.Add(0x51, 40);
        Assert.Null(sensors.Update(59_999));
        Assert.Equal(40, sensors.Update(60_000));
    }
}
