public class TemperatureTests
{
    private static uint Ryzen(double celsius) => (uint)(celsius / 0.125) << 21;

    [Fact]
    public void Decodes_ryzen_register_with_and_without_the_49_degree_offset()
    {
        Assert.Equal(50, SensorDecoder.Ryzen(Ryzen(50)));
        Assert.Equal(50, SensorDecoder.Ryzen(Ryzen(99) | 1u << 19));
        Assert.Equal(50, SensorDecoder.Ryzen(Ryzen(99) | 3u << 16));
        Assert.Equal(50, SensorDecoder.Ryzen(Ryzen(50) | 1u << 16));
    }

    [Fact]
    public void Implausible_ryzen_values_are_unknown()
    {
        Assert.Null(SensorDecoder.Ryzen(0));
        Assert.Null(SensorDecoder.Ryzen(uint.MaxValue & ~(1u << 19) & ~(3u << 16)));
        Assert.Null(SensorDecoder.Ryzen(Ryzen(20) | 1u << 19));
    }

    [Theory]
    [InlineData("AMD Ryzen 7 2700X Eight-Core Processor", 60)]
    [InlineData("AMD Ryzen 5 1600X Six-Core Processor", 50)]
    [InlineData("AMD Ryzen 7 1700X Eight-Core Processor", 50)]
    [InlineData("AMD Ryzen 7 1800X Eight-Core Processor", 50)]
    [InlineData("AMD Ryzen Threadripper 1950X 16-Core Processor", 43)]
    [InlineData("AMD Ryzen Threadripper 2990WX 32-Core Processor", 43)]
    [InlineData("AMD Ryzen 7 2700 Eight-Core Processor", 70)]
    [InlineData("AMD Ryzen 7 9800X3D 8-Core Processor", 70)]
    [InlineData("", 70)]
    public void Some_older_ryzens_report_more_than_they_have(string processor, double celsius) =>
        Assert.Equal(celsius, SensorDecoder.Ryzen(Ryzen(70), processor));

    [Theory]
    [InlineData(0x0190, 25.0)]
    [InlineData(0x02D4, 45.25)]
    [InlineData(0xE2D7, 45.25)] // unused bits are ignored
    [InlineData(0x0000, null)]
    [InlineData(0x1FF0, null)] // -1 °C
    [InlineData(0x0FFC, null)] // 255.75 °C
    public void Decodes_ddr5_register_in_quarter_degrees(int register, double? expected) =>
        Assert.Equal(expected, SensorDecoder.Ddr5((ushort)register));

    [Fact]
    public void Frame_is_readable_until_it_is_too_old()
    {
        var frame = new byte[TemperatureFrame.Size];
        var written = new Temperatures(47.6, 41.3);
        TemperatureFrame.Write(frame, written, 1000);
        Assert.Equal(written, TemperatureFrame.Read(frame, 1000));
        Assert.Equal(written, TemperatureFrame.Read(frame, 6000));
        Assert.Equal(default, TemperatureFrame.Read(frame, 6001));
        Assert.Equal(default, TemperatureFrame.Read(frame, 999));
    }

    [Fact]
    public void Each_temperature_can_be_missing_on_its_own()
    {
        var frame = new byte[TemperatureFrame.Size];
        TemperatureFrame.Write(frame, new(50, null), 1000);
        Assert.Equal(new(50, null), TemperatureFrame.Read(frame, 1000));
        TemperatureFrame.Write(frame, new(null, 40), 1000);
        Assert.Equal(new(null, 40), TemperatureFrame.Read(frame, 1000));
    }

    [Fact]
    public void A_frame_from_the_first_service_version_has_no_ram_temperature()
    {
        var frame = new byte[TemperatureFrame.Size];
        TemperatureFrame.Write(frame, new(50, 40), 1000);
        frame.AsSpan(12, 4).Clear(); // the first version never wrote these bytes
        Assert.Equal(new(50, null), TemperatureFrame.Read(frame, 1000));
    }

    [Fact]
    public void Empty_memory_and_unfinished_write_are_unknown()
    {
        var frame = new byte[TemperatureFrame.Size];
        Assert.Equal(default, TemperatureFrame.Read(frame, 0));
        TemperatureFrame.Write(frame, new(50, 40), 1000);
        frame[4] |= 1;
        Assert.Equal(default, TemperatureFrame.Read(frame, 1000));
        Assert.Equal(default, TemperatureFrame.Read(new byte[4], 1000));
    }

    [Fact]
    public void Frame_carries_the_board_sensors_and_memory_slots()
    {
        var frame = new byte[TemperatureFrame.Size];
        var board = new double?[BoardSensors.Count];
        (board[0], board[10]) = (28.5, 36);
        var slots = new double?[RamSensors.SlotCount];
        (slots[1], slots[7]) = (40, 39.5);
        TemperatureFrame.Write(frame, new(50, 40, board, slots, [0x0B, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x42]), 1000);
        var read = TemperatureFrame.Read(frame, 1000);
        Assert.Equal((50.0, 40.0), (read.Cpu, read.Ram));
        Assert.Equal(board, read.Board);
        Assert.Equal(slots, read.Slots);
        Assert.Equal([0x0B, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x42], read.BoardSources!);
        TemperatureFrame.Write(frame, new(50, 40), 2000);
        Assert.Null(TemperatureFrame.Read(frame, 2000).Board);
        Assert.Null(TemperatureFrame.Read(frame, 2000).Slots);
    }

    [Fact]
    public void The_previous_service_and_app_versions_still_understand_each_other()
    {
        var frame = new byte[TemperatureFrame.Size];
        TemperatureFrame.Write(frame, new(50, 40, new double?[BoardSensors.Count]), 1000);
        Assert.Equal(500, BitConverter.ToInt32(frame, 8));
        Assert.Equal(400, BitConverter.ToInt32(frame, 12));
        Assert.Equal(1000, BitConverter.ToInt64(frame, 16));
        frame.AsSpan(24).Clear(); // the previous service did not write any further
        Assert.Equal(new(50, 40), TemperatureFrame.Read(frame, 1000));
    }
}
