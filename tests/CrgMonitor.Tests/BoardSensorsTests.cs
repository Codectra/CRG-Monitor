public class BoardSensorsTests
{
    [Theory]
    [InlineData(0, 0xD441)]
    [InlineData(1, 0xD440)]
    [InlineData(0, 0xC732)]
    [InlineData(0, 0xD592)]
    public void Reads_all_sensors_of_a_supported_chip(int slot, int chipId)
    {
        var board = new FakeBoard { Slot = slot, ChipId = chipId }.Set(0, 28.5).Set(1, 41).Set(10, 36);
        var values = new BoardSensors(board).Update(0);
        Assert.Equal(BoardSensors.Count, values.Length);
        Assert.Equal(28.5, values[0]);
        Assert.Equal(41, values[1]);
        Assert.Equal(36, values[10]);
        Assert.Null(values[2]); // nothing is connected there
    }

    [Fact]
    public void Leaves_the_chip_free_for_other_programs()
    {
        var board = new FakeBoard().Set(0, 28);
        new BoardSensors(board).Update(0);
        Assert.False(board.ConfigOpen);
        Assert.False(board.Locked);
        Assert.Equal(0xFF, board.Page);
    }

    [Fact]
    public void Takes_over_a_page_that_another_program_never_released()
    {
        var board = new FakeBoard().Set(0, 28);
        var sensors = new BoardSensors(board);
        sensors.Update(0);
        board.TakePage();
        board.Set(0, 30);
        Assert.Equal(30, sensors.Update(2000)[0]);
    }

    [Fact]
    public void Impossible_values_are_unknown()
    {
        var board = new FakeBoard().Set(0, 28);
        board.Registers[0x102] = 0x80; // -128
        board.Registers[0x104] = 0x7F; // 127
        Assert.Equal([28.0, null, null], new BoardSensors(board).Update(0).Take(3));
    }

    [Fact]
    public void Reads_every_two_seconds_only()
    {
        var board = new FakeBoard().Set(0, 28);
        var sensors = new BoardSensors(board);
        sensors.Update(0);
        int reads = board.Reads;
        board.Set(0, 29);
        Assert.Equal(28, sensors.Update(1999)[0]);
        Assert.Equal(reads, board.Reads);
        Assert.Equal(29, sensors.Update(2000)[0]);
    }

    [Fact]
    public void Unknown_chip_is_searched_for_only_a_few_times_and_never_read()
    {
        var board = new FakeBoard { ChipId = 0xD428 };
        var sensors = new BoardSensors(board);
        for (long now = 0; now < 3_600_000; now += 1000) Assert.All(sensors.Update(now), Assert.Null);
        Assert.Equal(5, board.Searches);
        Assert.Equal(0, board.Reads);
        Assert.False(board.ConfigOpen);
    }

    [Theory]
    [InlineData(0x0000)]
    [InlineData(0x0A21)]
    [InlineData(0xFFFF)]
    public void Nonsense_chip_address_is_not_used(int address)
    {
        var board = new FakeBoard { Address = address };
        Assert.All(new BoardSensors(board).Update(0), Assert.Null);
        Assert.Equal(0, board.Reads);
    }

    [Fact]
    public void Busy_bus_keeps_the_last_values_for_ten_seconds()
    {
        var board = new FakeBoard().Set(0, 28);
        var sensors = new BoardSensors(board);
        sensors.Update(0);
        board.Available = false;
        Assert.Equal(28, sensors.Update(10_000)[0]);
        Assert.Null(sensors.Update(12_000)[0]);
        board.Available = true;
        Assert.Equal(28, sensors.Update(14_000)[0]);
    }

    [Fact]
    public void A_bus_busy_from_the_start_does_not_use_up_the_attempts()
    {
        var board = new FakeBoard { Available = false }.Set(0, 28);
        var sensors = new BoardSensors(board);
        for (long now = 0; now < 600_000; now += 1000) sensors.Update(now);
        board.Available = true;
        Assert.Equal(28, sensors.Update(602_000)[0]);
    }

    [Fact]
    public void Reset_searches_again()
    {
        var board = new FakeBoard().Set(0, 28);
        var sensors = new BoardSensors(board);
        sensors.Update(0);
        sensors.Reset();
        board.Address = 0x0A40; // the firmware may place the chip elsewhere after the PC wakes up
        Assert.Equal(28, sensors.Update(100)[0]);
        Assert.Equal(2, board.Searches);
    }

    [Fact]
    public void Shows_only_inputs_that_the_chip_uses_for_temperatures()
    {
        var board = new FakeBoard().Set(0, 29.5).Set(3, 72).Set(7, 106).Set(8, 70);
        (board.Registers[0x1A0], board.Registers[0x1A3], board.Registers[0x1A7]) = (0x0B, 0xC2, 0x66); // thermistor 0, AMD TSI with a flag, a voltage
        var sensors = new BoardSensors(board);
        var values = sensors.Update(0);
        Assert.Equal((29.5, 72.0), (values[0], values[3]));
        Assert.Null(values[7]);
        Assert.Null(values[8]); // a disabled input
        Assert.Equal([0x0B, 0, 0, 0x42, 0, 0, 0, 0x66, 0, 0, 0], sensors.Sources);
    }

    [Fact]
    public void A_chip_that_does_not_describe_its_inputs_shows_all_of_them()
    {
        var sensors = new BoardSensors(new FakeBoard().Set(0, 29.5).Set(7, 40));
        Assert.Equal((29.5, 40.0), (sensors.Update(0)[0], sensors.Update(0)[7]));
        Assert.All(sensors.Sources, source => Assert.Equal(0, source));
    }

    [Theory]
    [InlineData(0x00, null)]
    [InlineData(0x01, "Nuvoton")]
    [InlineData(0x02, "Diode 0")]
    [InlineData(0x07, "Diode 2")]
    [InlineData(0x08, "Thermistor 14")]
    [InlineData(0x0B, "Thermistor 0")]
    [InlineData(0x10, "Thermistor 5")]
    [InlineData(0x18, "Thermistor 13")]
    [InlineData(0x19, null)]
    [InlineData(0x20, "CPU (PECI)")]
    [InlineData(0x30, "Chipset")]
    [InlineData(0x38, "SMBus 0")]
    [InlineData(0x40, "DIMM 2")]
    [InlineData(0x42, "CPU (AMD TSI)")]
    [InlineData(0x49, "CPU (AMD TSI)")]
    [InlineData(0x4A, null)]
    [InlineData(0x50, "Virtual 0")]
    [InlineData(0x57, "Virtual 7")]
    [InlineData(0x60, null)]
    public void Inputs_have_names_only_when_they_are_temperatures(byte source, string? name) => Assert.Equal(name, BoardSensors.SourceName(source));
}
