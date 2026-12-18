using System.Text;

public class SmbiosTests
{
    /// <summary>One structure: its type, the formatted part after the four bytes of the header, and its strings.</summary>
    private static byte[] Structure(byte type, byte[] formatted, params string[] strings)
    {
        var bytes = new List<byte> { type, (byte)(4 + formatted.Length), 0, 0 };
        bytes.AddRange(formatted);
        foreach (string text in strings) bytes.AddRange([.. Encoding.ASCII.GetBytes(text), 0]);
        if (strings.Length == 0) bytes.Add(0);
        bytes.Add(0);
        return [.. bytes];
    }

    /// <summary>The header that Windows puts in front, the structures and the end.</summary>
    private static byte[] Table(params byte[][] structures)
    {
        var table = structures.SelectMany(structure => structure).Concat(Structure(127, [])).ToArray();
        return [0, 3, 6, 0, .. BitConverter.GetBytes(table.Length), .. table];
    }

    /// <summary>The formatted part of a structure, with the given bytes at the given offsets from the start of the structure.</summary>
    private static byte[] Formatted(int length, params (int Offset, int Value, int Size)[] values)
    {
        var formatted = new byte[length - 4];
        foreach (var (offset, value, size) in values)
            for (int i = 0; i < size; i++) formatted[offset - 4 + i] = (byte)(value >> 8 * i);
        return formatted;
    }

    private static byte[] Strings(byte type, int length, params string[] strings) =>
        Structure(type, Formatted(length, (0x04, 1, 1), (0x05, 2, 1)), strings);

    private static byte[] Chassis(int kind) => Structure(3, Formatted(0x0D, (0x05, kind, 1)));

    private static byte[] Module(int size, int type, int extended = 0) =>
        Structure(17, Formatted(0x22, (0x0C, size, 2), (0x12, type, 1), (0x1C, extended, 4)));

    [Fact]
    public void A_desktop_board_and_two_ddr5_modules_are_read()
    {
        var machine = Smbios.Parse(Table(
            Strings(1, 0x1B, "To Be Filled By O.E.M.", "To Be Filled By O.E.M."),
            Strings(2, 0x0F, "ASRock", "X870 Steel Legend WiFi"),
            Chassis(3),
            // 32 GB does not fit into the short field, which counts up to 32766 MB.
            Module(0x7FFF, 0x22, extended: 32768), Module(0, 0x02), Module(0x7FFF, 0x22, extended: 32768)));

        Assert.Null(machine.Maker);
        Assert.Null(machine.Model);
        Assert.Equal("ASRock", machine.BoardMaker);
        Assert.Equal("X870 Steel Legend WiFi", machine.BoardModel);
        Assert.False(machine.IsNotebook);
        Assert.Equal([new(32768, "DDR5"), new(32768, "DDR5")], machine.Memory);
    }

    [Fact]
    public void A_notebook_is_recognized_by_its_chassis()
    {
        var machine = Smbios.Parse(Table(
            Strings(1, 0x1B, "Micro-Star International Co., Ltd.", "GE72 2QF"),
            Chassis(10),
            Module(0x7FFF, 0x18, extended: 16384)));

        Assert.Equal("Micro-Star International Co., Ltd.", machine.Maker);
        Assert.Equal("GE72 2QF", machine.Model);
        Assert.True(machine.IsNotebook);
        Assert.Equal([new(16384, "DDR3")], machine.Memory);
    }

    [Fact]
    public void Serial_numbers_never_leave_the_table()
    {
        var machine = Smbios.Parse(Table(
            Structure(1, Formatted(0x1B, (0x04, 1, 1), (0x05, 2, 1), (0x07, 3, 1)), "Maker", "Model", "SN-SECRET-1"),
            Structure(2, Formatted(0x0F, (0x04, 1, 1), (0x05, 2, 1), (0x07, 3, 1)), "Board maker", "Board", "SN-SECRET-2"),
            Structure(17, Formatted(0x22, (0x0C, 8192, 2), (0x12, 0x1A, 1), (0x18, 1, 1)), "SN-SECRET-3")));

        Assert.DoesNotContain("SECRET", machine.ToString());
        Assert.DoesNotContain(machine.Memory, module => module.ToString().Contains("SECRET"));
        Assert.Equal([new(8192, "DDR4")], machine.Memory);
    }

    [Fact]
    public void A_broken_table_gives_what_it_can()
    {
        byte[] broken = Structure(1, Formatted(0x1B, (0x04, 9, 1)), "Only one");
        byte[] cut = [17, 0x22, 0, 0, 1, 2, 3];
        var table = Table(Strings(2, 0x0F, "ASUSTeK COMPUTER INC.", "ROG STRIX B650E-F GAMING WIFI"), broken);
        table = [.. table[..^Structure(127, []).Length], .. cut];

        var machine = Smbios.Parse(table);

        Assert.Equal("ASUSTeK COMPUTER INC.", machine.BoardMaker);
        Assert.Null(machine.Maker);
        Assert.Empty(machine.Memory);
        Assert.Equal(MachineInfo.Unknown, Smbios.Parse([]));
    }
}
