using System.Buffers.Binary;
using System.Text;

namespace CrgMonitor.Core;

/// <param name="Type">For example DDR5, empty when it is not known.</param>
public sealed record MemoryModule(int SizeMb, string Type);

/// <summary>What the firmware says about the computer. Serial numbers are never read.</summary>
/// <param name="Maker">Maker of the whole computer, null when the firmware leaves it empty, as on most self-built ones.</param>
/// <param name="IsNotebook">Null when the firmware does not say.</param>
public sealed record MachineInfo(string? Maker, string? Model, string? BoardMaker, string? BoardModel, bool? IsNotebook, IReadOnlyList<MemoryModule> Memory)
{
    public static readonly MachineInfo Unknown = new(null, null, null, null, null, []);
}

/// <summary>Reads the SMBIOS table, as GetSystemFirmwareTable returns it. A broken table gives what can be read before the break.</summary>
public static class Smbios
{
    private const int HeaderSize = 8;
    private const byte SystemType = 1, BoardType = 2, ChassisType = 3, MemoryType = 17, EndType = 127;

    /// <summary>Portable, laptop, notebook, sub notebook, tablet, convertible and detachable.</summary>
    private static readonly int[] NotebookChassis = [8, 9, 10, 14, 30, 31, 32];

    /// <summary>What makers write when they leave a field empty.</summary>
    private static readonly string[] Placeholders =
    [
        "To Be Filled By O.E.M.", "Default string", "System Product Name", "System manufacturer",
        "Not Applicable", "Not Specified", "O.E.M.", "None",
    ];

    public static MachineInfo Parse(ReadOnlySpan<byte> raw)
    {
        if (raw.Length < HeaderSize) return MachineInfo.Unknown;
        int length = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(raw[4..]), (uint)(raw.Length - HeaderSize));
        var table = raw.Slice(HeaderSize, length);
        string? maker = null, model = null, boardMaker = null, boardModel = null;
        bool? notebook = null;
        var memory = new List<MemoryModule>();

        int position = 0;
        while (position + 4 <= table.Length)
        {
            byte type = table[position];
            int formattedLength = table[position + 1];
            if (formattedLength < 4 || position + formattedLength > table.Length) break;
            var formatted = table.Slice(position, formattedLength);
            int end = table[(position + formattedLength)..].IndexOf((ReadOnlySpan<byte>)[0, 0]);
            if (end < 0) break;
            var strings = table.Slice(position + formattedLength, end + 1);
            position += formattedLength + end + 2;

            switch (type)
            {
                case SystemType:
                    maker = Text(strings, Byte(formatted, 0x04));
                    model = Text(strings, Byte(formatted, 0x05));
                    break;
                case BoardType:
                    boardMaker = Text(strings, Byte(formatted, 0x04));
                    boardModel = Text(strings, Byte(formatted, 0x05));
                    break;
                case ChassisType when Byte(formatted, 0x05) is >= 0 and int chassis:
                    notebook = NotebookChassis.Contains(chassis & 0x7F);
                    break;
                case MemoryType when Module(formatted) is { } module:
                    memory.Add(module);
                    break;
                case EndType:
                    position = table.Length;
                    break;
            }
        }
        return new(maker, model, boardMaker, boardModel, notebook, memory);
    }

    /// <summary>Null for an empty slot or an unknown size.</summary>
    private static MemoryModule? Module(ReadOnlySpan<byte> formatted)
    {
        int size = Word(formatted, 0x0C);
        int megabytes = size switch
        {
            < 0 or 0 or 0xFFFF => 0,
            0x7FFF => (int)(DoubleWord(formatted, 0x1C) & 0x7FFFFFFF),
            _ when (size & 0x8000) != 0 => (size & 0x7FFF) / 1024,
            _ => size,
        };
        return megabytes > 0 ? new(megabytes, TypeName(Byte(formatted, 0x12))) : null;
    }

    private static string TypeName(int type) => type switch
    {
        0x12 => "DDR",
        0x13 => "DDR2",
        0x18 => "DDR3",
        0x1A => "DDR4",
        0x1B => "LPDDR",
        0x1C => "LPDDR2",
        0x1D => "LPDDR3",
        0x1E => "LPDDR4",
        0x22 => "DDR5",
        0x23 => "LPDDR5",
        _ => "",
    };

    /// <summary>Strings are numbered from one, zero means none. A placeholder counts as none.</summary>
    private static string? Text(ReadOnlySpan<byte> strings, int number)
    {
        if (number <= 0) return null;
        foreach (var range in strings.Split((byte)0))
        {
            if (--number > 0) continue;
            string text = Encoding.UTF8.GetString(strings[range]).Trim();
            return text.Length == 0 || Placeholders.Contains(text, StringComparer.OrdinalIgnoreCase) ? null : text;
        }
        return null;
    }

    /// <summary>The offsets count from the start of the structure. -1 when the structure is shorter.</summary>
    private static int Byte(ReadOnlySpan<byte> formatted, int offset) => offset < formatted.Length ? formatted[offset] : -1;

    private static int Word(ReadOnlySpan<byte> formatted, int offset) =>
        offset + 2 <= formatted.Length ? BinaryPrimitives.ReadUInt16LittleEndian(formatted[offset..]) : -1;

    private static uint DoubleWord(ReadOnlySpan<byte> formatted, int offset) =>
        offset + 4 <= formatted.Length ? BinaryPrimitives.ReadUInt32LittleEndian(formatted[offset..]) : 0;
}
