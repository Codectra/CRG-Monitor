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
    [InlineData(45 << 3, 0, false, false, 45.0)]
    [InlineData((45 << 3) + 5, 0, false, false, 45.625)]
    [InlineData((45 + 49) << 3, 3, false, false, 45.0)]
    [InlineData(((45 + 49) << 3) + 3, 3, false, true, 45.0)]   // an FX leaves the lowest bits undefined there
    [InlineData(((45 + 49) << 3) + 3, 3, false, false, 45.375)]
    [InlineData((45 << 3) + 3, 0, false, true, 45.375)]
    [InlineData(45 << 3, 0, true, false, 45.0)]
    [InlineData((45 + 49) << 3, 3, true, false, null)]         // the indirect register means something else there
    [InlineData(45 << 3, 1, true, false, null)]
    [InlineData(0, 0, false, false, null)]
    [InlineData(0x7FF, 0, false, false, null)]
    public void Decodes_processors_before_ryzen(int eighths, int range, bool indirect, bool coarse, double? expected) =>
        Assert.Equal(expected, SensorDecoder.OlderAmd((uint)eighths << 21 | (uint)range << 16 | 0xFFF, indirect, coarse));

    [Theory]
    [InlineData(0x883D0800, 0x00640000, 39.0)]   // 61 degrees below 100
    [InlineData(0x883D0800, 0x05691400, 44.0)]   // 61 degrees below 105, the other fields do not matter
    [InlineData(0x88000003, 0x00640000, 100.0)]  // at the limit
    [InlineData(0x883D0800, 0x00000000, 39.0)]   // a processor that does not tell its limit
    [InlineData(0x00000000, 0x00640000, null)]   // a virtual computer answers zeros
    [InlineData(0x083D0800, 0x00640000, null)]   // marked as not valid
    [InlineData(0x00000800, 0x00640000, null)]   // the same with only an old alarm left, it must not look like 100
    [InlineData(0xFFFFFFFF, 0x00640000, null)]
    public void Decodes_intel_processors(ulong status, ulong target, double? expected) => Assert.Equal(expected, SensorDecoder.Intel(status, target));

    [Theory]
    [InlineData(0x0190, 25.0)]
    [InlineData(0x02A4, 42.25)]
    [InlineData(0xC2A4, 42.25)] // alarm bits are ignored
    [InlineData(0x1FF0, null)]  // -1 °C
    [InlineData(0x0000, null)]
    [InlineData(0xFFFF, null)]
    public void Decodes_sensors_of_older_memory(int register, double? expected) => Assert.Equal(expected, SensorDecoder.Jc42((ushort)register));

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
    public void The_state_of_the_service_travels_with_the_temperatures()
    {
        var frame = new byte[TemperatureFrame.Size];
        TemperatureFrame.Write(frame, new(50, 40), 1000, new([0xD441, 0x8689], "RAM: no sensor found."));
        var state = TemperatureFrame.ReadState(frame, 1000);
        Assert.Equal([0xD441, 0x8689], state!.ChipIds);
        Assert.Equal("RAM: no sensor found.", state.Text);
        Assert.Equal(new(50, 40), TemperatureFrame.Read(frame, 1000));
        Assert.Null(TemperatureFrame.ReadState(frame, 6001));
    }

    [Fact]
    public void A_frame_without_a_state_reads_as_an_older_service()
    {
        var page = new byte[4096]; // the app maps whole pages, the part an older service does not write stays zero
        TemperatureFrame.Write(page, new(50, 40), 1000);
        Assert.Null(TemperatureFrame.ReadState(page, 1000));
        Assert.Equal(new(50, 40), TemperatureFrame.Read(page, 1000));
        Assert.Null(TemperatureFrame.ReadState(new byte[4], 1000));
    }

    [Fact]
    public void The_state_comes_after_everything_older_apps_read()
    {
        const int olderAppsRead = 112; // the size of the frame before the state was added
        byte[] with = new byte[TemperatureFrame.Size], without = new byte[TemperatureFrame.Size];
        var values = new Temperatures(50, 40, new double?[BoardSensors.Count], new double?[RamSensors.SlotCount], new byte[BoardSensors.Count]);
        TemperatureFrame.Write(with, values, 1000, new([0xD441], "CPU: no temperature."));
        TemperatureFrame.Write(without, values, 1000);
        Assert.Equal(without[..olderAppsRead], with[..olderAppsRead]);
        Assert.InRange(TemperatureFrame.Size, olderAppsRead + 1, 4096);
    }

    [Fact]
    public void A_long_text_is_cut_between_letters()
    {
        var frame = new byte[TemperatureFrame.Size];
        TemperatureFrame.Write(frame, new(50, 40), 1000, new([], new string('é', 1000)));
        string text = TemperatureFrame.ReadState(frame, 1000)!.Text;
        Assert.InRange(System.Text.Encoding.UTF8.GetByteCount(text), 398, 400);
        Assert.DoesNotContain('�', text);
        Assert.EndsWith("é", text);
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
