using System.Text;
using CrgMonitor;

public class DiskProbeTests
{
    /// <summary>The answer of Windows about a disk.</summary>
    private static byte[] Device(string model, string serial = "", int bus = 17)
    {
        var answer = new byte[1024];
        BitConverter.TryWriteBytes(answer.AsSpan(16), model.Length == 0 ? 0 : 100);
        BitConverter.TryWriteBytes(answer.AsSpan(24), serial.Length == 0 ? 0 : 200);
        BitConverter.TryWriteBytes(answer.AsSpan(28), bus);
        Encoding.ASCII.GetBytes(model).CopyTo(answer, 100);
        Encoding.ASCII.GetBytes(serial).CopyTo(answer, 200);
        return answer;
    }

    private static byte[] Temperature(short celsius, ushort sensors = 1)
    {
        var answer = new byte[1024];
        BitConverter.TryWriteBytes(answer.AsSpan(12), sensors);
        BitConverter.TryWriteBytes(answer.AsSpan(26), celsius);
        return answer;
    }

    [Fact]
    public void Reads_the_model_and_the_serial_number()
    {
        Assert.Equal(("Example SSD", "S1"), DiskProbe.ParseDevice(Device("  Example SSD  ", "S1")));
        Assert.Equal(("Example SSD", ""), DiskProbe.ParseDevice(Device("Example SSD")));
    }

    [Fact]
    public void Other_kinds_of_disks_and_damaged_answers_are_left_alone()
    {
        Assert.Null(DiskProbe.ParseDevice(Device("SATA disk", bus: 11)));
        Assert.Null(DiskProbe.ParseDevice(Device("")));
        Assert.Null(DiskProbe.ParseDevice(Device("   ")));
        var damaged = Device("Example SSD");
        BitConverter.TryWriteBytes(damaged.AsSpan(16), 5000);
        Assert.Null(DiskProbe.ParseDevice(damaged));
        BitConverter.TryWriteBytes(damaged.AsSpan(16), -1);
        Assert.Null(DiskProbe.ParseDevice(damaged));
    }

    [Theory]
    [InlineData(45, 1, 45.0)]
    [InlineData(45, 0, null)]
    [InlineData(0, 1, null)]
    [InlineData(short.MinValue, 1, null)]
    [InlineData(126, 1, null)]
    public void Reads_a_plausible_temperature_only(short celsius, ushort sensors, double? expected) =>
        Assert.Equal(expected, DiskProbe.ParseTemperature(Temperature(celsius, sensors)));

    [Fact]
    public void The_order_of_disks_does_not_depend_on_how_windows_numbers_them()
    {
        (string, string, double?, bool) first = ("A", "S1", 40, false), second = ("A", "S2", null, false), other = ("B", "S0", 50, false);
        Assert.Equal([("A", 40), ("A", null), ("B", 50)], DiskProbe.Order([other, second, first]));
        Assert.Equal([("A", 40), ("A", null), ("B", 50)], DiskProbe.Order([first, other, second]));
    }

    [Fact]
    public void The_disk_with_windows_is_the_first_one()
    {
        Assert.Equal([("B", 50), ("A", 40), ("C", 30)], DiskProbe.Order([("C", "", 30, false), ("A", "", 40, false), ("B", "", 50, true)]));
        Assert.InRange(DiskProbe.SystemDisk(), 0, 100);
    }
}
