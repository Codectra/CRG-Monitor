public class SensorIdTests
{
    [Fact]
    public void Collects_everything_that_has_a_value()
    {
        var board = new double?[BoardSensors.Count];
        (board[0], board[10]) = (28.5, 36);
        var slots = new double?[RamSensors.SlotCount];
        (slots[1], slots[3]) = (41, 42);
        var all = SensorId.Collect(new(67, 42, board, slots, [0x0B, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]), 33, [("Samsung SSD", 38), ("Samsung SSD", 40), ("Other; disk", 45)]);
        Assert.Equal(
        [
            new("temp:cpu", 67), new("temp:gpu", 33), new("temp:ram", 42), new("ram:2", 41), new("ram:4", 42), new("board:1", 28.5, "Thermistor 0"), new("board:11", 36),
            new("disk:Samsung SSD", 38), new("disk:Samsung SSD #2", 40), new("disk:Other  disk", 45),
        ], all);
        Assert.All(all, reading => Assert.True(SensorId.IsKnown(reading.Id)));
    }

    [Fact]
    public void A_disk_without_a_value_does_not_give_its_name_to_its_twin() =>
        Assert.Equal([new("disk:A #2", 40)], SensorId.Collect(default, null, [("A", null), ("A", 40)]));

    [Fact]
    public void Without_the_service_only_the_gpu_and_disks_are_offered() =>
        Assert.Equal([SensorId.Gpu, "disk:A"], SensorId.Collect(default, 33, [("A", 38)]).Select(reading => reading.Id));

    [Fact]
    public void The_menu_shows_what_the_chip_knows_about_an_input()
    {
        Assert.Equal("Doska 1: Thermistor 0", new SensorReading("board:1", 29.5, "Thermistor 0").Title("Doska"));
        Assert.Equal("Doska 2", new SensorReading("board:2", 40).Title("Doska"));
        Assert.Equal("CPU", new SensorReading("temp:cpu", 70).Title("Doska"));
    }

    [Theory]
    [InlineData("temp:cpu", "CPU", "CPU")]
    [InlineData("ram:2", "RAM 2", "RAM 2")]
    [InlineData("board:1", "Doska 1", "MB 1")]
    [InlineData("disk:Example NVMe SSD 2TB", "Example NVMe SSD 2TB", "SSD")]
    public void Sensors_have_a_title_and_a_short_default_name(string id, string title, string name)
    {
        Assert.Equal(title, SensorId.Title(id, "Doska"));
        Assert.Equal(name, SensorId.DefaultName(id));
        Assert.Contains(SensorId.DefaultLimit(id), StripEntry.LimitChoices);
    }
}
