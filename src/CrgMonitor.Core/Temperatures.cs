using System.Runtime.InteropServices;
using System.Text;

namespace CrgMonitor.Core;

/// <summary>Temperatures in °C that need admin rights to read, so the service provides them.</summary>
/// <param name="Ram">The hottest memory module.</param>
/// <param name="Board">Sensors connected to the motherboard, null when there are none.</param>
/// <param name="Slots">Memory modules by their slot, null when none can be read.</param>
/// <param name="BoardSources">What is connected to each board sensor, null when it is not known.</param>
public readonly record struct Temperatures(double? Cpu, double? Ram, double?[]? Board = null, double?[]? Slots = null, byte[]? BoardSources = null);

/// <summary>What the service says about itself, so that a report can tell why a temperature is missing.</summary>
/// <param name="ChipIds">The chips found on the motherboard.</param>
/// <param name="Text">One line in English for each part that does not work, for example "RAM: no sensor found.".</param>
public sealed record ServiceState(IReadOnlyList<int> ChipIds, string Text);

/// <summary>Turns raw sensor registers into °C. Implausible values become null.</summary>
public static class SensorDecoder
{
    /// <summary>Models whose register is higher than the real temperature, so that their fans start earlier. The same table is in the k10temp driver of Linux.</summary>
    private static readonly (string Model, int Offset)[] RaisedRyzens =
    [
        ("Ryzen 5 1600X", 20), ("Ryzen 7 1700X", 20), ("Ryzen 7 1800X", 20), ("Ryzen 7 2700X", 10),
        ("Ryzen Threadripper 19", 27), ("Ryzen Threadripper 29", 27),
    ];

    /// <param name="processor">Full name of the processor.</param>
    public static double? Ryzen(uint register, string processor = "")
    {
        double celsius = (register >> 21) * 0.125;
        bool shiftedRange = (register & 1u << 19) != 0 || (register >> 16 & 3) == 3;
        if (shiftedRange) celsius -= 49;
        foreach (var (model, offset) in RaisedRyzens)
            if (processor.Contains(model, StringComparison.Ordinal)) celsius -= offset;
        return Plausible(celsius);
    }

    /// <summary>AMD processors before Ryzen, families 15h and 16h.</summary>
    /// <param name="indirect">The register was read through the SMU, where only one of its ranges holds the temperature.</param>
    /// <param name="coarse">The first processors of family 15h (FX) leave two bits of the shifted range undefined.</param>
    public static double? OlderAmd(uint register, bool indirect = false, bool coarse = false)
    {
        uint range = register >> 16 & 3, eighths = register >> 21;
        if (range == 3 && coarse) eighths &= 0x7FC;
        return indirect && range != 0 ? null : Plausible(eighths * 0.125 - (range == 3 ? 49 : 0));
    }

    /// <summary>Intel processors tell how far they are from the temperature at which they slow down.</summary>
    /// <param name="status">Register IA32_PACKAGE_THERM_STATUS.</param>
    /// <param name="target">Register MSR_TEMPERATURE_TARGET.</param>
    public static double? Intel(ulong status, ulong target)
    {
        const ulong valid = 1u << 31; // some processors clear it when they are too cold to measure
        int limit = (int)(target >> 16 & 0xFF), distance = (int)(status >> 16 & 0xFF);
        return (status & valid) == 0 ? null : Plausible((limit == 0 ? 100 : limit) - distance);
    }

    /// <summary>Register MR49:MR50 of a DDR5 module: bits 2 to 12 hold a signed value in quarters of a degree.</summary>
    public static double? Ddr5(ushort register)
    {
        int quarters = register >> 2 & 0x7FF;
        if ((quarters & 0x400) != 0) quarters -= 0x800;
        return Plausible(quarters * 0.25);
    }

    /// <summary>Register 5 of a JC-42.4 sensor, which older memory modules have: a signed 13-bit value in sixteenths of a degree.</summary>
    public static double? Jc42(ushort register) => Plausible(((register & 0xFFF) - (register & 0x1000)) / 16.0);

    /// <summary>A signed whole number and a top bit worth half a degree.</summary>
    public static double? Board(byte whole, byte half = 0) => Plausible((sbyte)whole + (half >> 7) * 0.5);

    private static double? Plausible(double celsius) => celsius is >= 1 and <= 125 ? celsius : null;
}

/// <summary>The shared memory in which the service passes temperatures to the app.</summary>
public static class TemperatureFrame
{
    public const int Size = StateOffset + StateHeader + MaxTextBytes;
    public const string SectionName = @"Global\CrgMonitorCpuTemp";
    /// <summary>Makes the program of the service read only for a portable strip. After it comes the name of a mutex that the strip owns as long as it wants the temperatures.</summary>
    public const string ForStripArgument = "--for-strip";

    private const uint Magic = 0x54475243; // "CRGT"
    private const uint StateMagic = 0x53475243; // "CRGS"
    private const int Unavailable = int.MinValue;

    // Layout: magic, sequence (odd while a write is in progress), CPU * 10, RAM * 10, tick in ms, board sensors * 10, memory slots * 10, kinds of board sensors as bytes,
    // then the state of the service: its magic, the number of chips, the chips, the length of the text and the text in UTF-8.
    // New values go to the end, so different versions of the service and the app understand each other.
    // The app maps whole pages, so with an older service it reads zeros where the newer values would be.
    private const int FirstBoardValue = 6, FirstSlotValue = FirstBoardValue + BoardSensors.Count;
    private const int SourcesOffset = (FirstSlotValue + RamSensors.SlotCount) * 4;
    private const int StateOffset = SourcesOffset + (BoardSensors.Count + 3) / 4 * 4;
    private const int MaxChips = 2, MaxTextBytes = 400, StateHeader = (3 + MaxChips) * 4;

    /// <param name="state">Null leaves the state empty, as an older service does.</param>
    public static void Write(Span<byte> frame, Temperatures values, long tickMs, ServiceState? state = null)
    {
        var ints = MemoryMarshal.Cast<byte, int>(frame);
        ref int sequence = ref ints[1];
        int start = Volatile.Read(ref sequence) | 1;
        Volatile.Write(ref sequence, start);
        Thread.MemoryBarrier();
        ints[0] = (int)Magic;
        ints[2] = Encode(values.Cpu);
        ints[3] = Encode(values.Ram);
        EncodeAll(values.Board, ints.Slice(FirstBoardValue, BoardSensors.Count));
        EncodeAll(values.Slots, ints.Slice(FirstSlotValue, RamSensors.SlotCount));
        var sources = frame.Slice(SourcesOffset, BoardSensors.Count);
        sources.Clear();
        values.BoardSources?.CopyTo(sources);
        var stateArea = frame.Slice(StateOffset, StateHeader + MaxTextBytes);
        stateArea.Clear();
        if (state is not null) WriteState(stateArea, state);
        MemoryMarshal.Cast<byte, long>(frame)[2] = tickMs;
        Thread.MemoryBarrier();
        Volatile.Write(ref sequence, unchecked(start + 1));
    }

    public static Temperatures Read(ReadOnlySpan<byte> frame, long nowMs, int maxAgeMs = 5000)
    {
        if (frame.Length < StateOffset) return default;
        var ints = MemoryMarshal.Cast<byte, int>(frame);
        int before = Volatile.Read(in ints[1]);
        Thread.MemoryBarrier();
        uint magic = (uint)ints[0];
        var values = new Temperatures(Decode(ints[2]), Decode(ints[3]), DecodeAll(ints.Slice(FirstBoardValue, BoardSensors.Count)), DecodeAll(ints.Slice(FirstSlotValue, RamSensors.SlotCount)), DecodeSources(frame.Slice(SourcesOffset, BoardSensors.Count)));
        long tick = MemoryMarshal.Cast<byte, long>(frame)[2];
        Thread.MemoryBarrier();
        bool consistent = (before & 1) == 0 && Volatile.Read(in ints[1]) == before;
        long age = nowMs - tick;
        return consistent && magic == Magic && age >= 0 && age <= maxAgeMs ? values : default;
    }

    /// <summary>Null when there is no fresh frame, or the service is older and does not publish its state.</summary>
    public static ServiceState? ReadState(ReadOnlySpan<byte> frame, long nowMs, int maxAgeMs = 5000)
    {
        if (frame.Length < Size) return null;
        var ints = MemoryMarshal.Cast<byte, int>(frame);
        int before = Volatile.Read(in ints[1]);
        Thread.MemoryBarrier();
        uint magic = (uint)ints[0];
        var area = frame.Slice(StateOffset, StateHeader + MaxTextBytes);
        var header = MemoryMarshal.Cast<byte, int>(area[..StateHeader]);
        ServiceState? state = null;
        if ((uint)header[0] == StateMagic)
        {
            int chips = Math.Clamp(header[1], 0, MaxChips), length = Math.Clamp(header[2 + MaxChips], 0, MaxTextBytes);
            state = new(header.Slice(2, chips).ToArray(), Encoding.UTF8.GetString(area.Slice(StateHeader, length)));
        }
        long tick = MemoryMarshal.Cast<byte, long>(frame)[2];
        Thread.MemoryBarrier();
        bool consistent = (before & 1) == 0 && Volatile.Read(in ints[1]) == before;
        long age = nowMs - tick;
        return consistent && magic == Magic && age >= 0 && age <= maxAgeMs ? state : null;
    }

    private static void WriteState(Span<byte> area, ServiceState state)
    {
        var header = MemoryMarshal.Cast<byte, int>(area[..StateHeader]);
        header[0] = (int)StateMagic;
        int chips = Math.Min(state.ChipIds.Count, MaxChips);
        header[1] = chips;
        for (int i = 0; i < chips; i++) header[2 + i] = state.ChipIds[i];
        // Only whole letters, so that a long text never ends with half of one.
        var text = area[StateHeader..];
        int used = 0;
        foreach (var letter in state.Text.EnumerateRunes())
        {
            if (used + letter.Utf8SequenceLength > text.Length) break;
            used += letter.EncodeToUtf8(text[used..]);
        }
        header[2 + MaxChips] = used;
    }

    private static void EncodeAll(double?[]? values, Span<int> ints)
    {
        for (int i = 0; i < ints.Length; i++) ints[i] = Encode(values?[i]);
    }

    /// <summary>Null when there is no value at all.</summary>
    private static double?[]? DecodeAll(ReadOnlySpan<int> ints)
    {
        double?[]? values = null;
        for (int i = 0; i < ints.Length; i++)
            if (Decode(ints[i]) is double celsius) (values ??= new double?[ints.Length])[i] = celsius;
        return values;
    }

    private static byte[]? DecodeSources(ReadOnlySpan<byte> sources) => sources.ContainsAnyExcept((byte)0) ? sources.ToArray() : null;

    private static int Encode(double? celsius) => celsius is double c ? (int)Math.Round(c * 10) : Unavailable;

    // Zero means unavailable too: the first service version left the RAM value empty.
    private static double? Decode(int value) => value > 0 ? value / 10.0 : null;
}
