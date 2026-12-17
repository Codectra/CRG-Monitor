namespace CrgMonitor.Core;

/// <summary>Access to the I/O ports of the motherboard chip. Everything happens between Lock and Unlock.</summary>
public interface IBoardPorts
{
    /// <summary>Takes the lock that monitoring tools share. False when the bus is busy or not available.</summary>
    bool Lock();
    void Unlock();
    /// <summary>Slot 0 is configured through ports 0x2E and 0x2F, slot 1 through 0x4E and 0x4F. Forgets the ports that were allowed.</summary>
    bool SelectSlot(int slot);
    /// <summary>Lets the driver find the address of the opened chip and allow its ports.</summary>
    bool AllowChipPorts();
    byte? Read(ushort port);
    bool Write(ushort port, byte value);
}

/// <summary>Reads the temperature sensors connected to the motherboard, for example the water of a liquid cooler.</summary>
/// <param name="second">Access to the second chip that some boards have. The driver allows the ports of one chip at a time.</param>
public sealed class BoardSensors(IBoardPorts ports, IBoardPorts? second = null)
{
    public const int Count = 11;

    // Chips that name their inputs use numbers up to 0x7F, see SourceName.
    internal const byte SystemSource = 0x80, CpuSocketSource = 0x81, ChipsetSource = 0x82, AuxiliarySource = 0x88;

    private const long ReadEveryMs = 2000, SearchEveryMs = 60_000, KeepMs = 10_000;
    private const int SearchAttempts = 5;

    private static readonly double?[] Nothing = new double?[Count];

    private readonly List<BoardChip> _chips = [];
    private readonly List<int> _chipIds = [];
    private double?[] _last = Nothing;
    private byte[] _sources = new byte[Count];
    private int _attemptsLeft = SearchAttempts;
    private long _nextAccess = long.MinValue, _lastSuccess;

    /// <summary>What is connected to each input as the chip describes it, see SourceName. All zeros when it does not say.</summary>
    public IReadOnlyList<byte> Sources => _sources;

    /// <summary>The numbers of the chips that answered to the last search, also of those that are not supported.</summary>
    public IReadOnlyList<int> ChipIds => _chipIds;

    /// <summary>Call as often as you like, the bus is used only when a new reading is due.</summary>
    public double?[] Update(long nowMs)
    {
        if (nowMs < _nextAccess || _chips.Count == 0 && _attemptsLeft == 0) return _last;
        _nextAccess = nowMs + ReadEveryMs;

        double?[] values = Nothing;
        if (ports.Lock())
        {
            try
            {
                if (_chips.Count == 0)
                {
                    _attemptsLeft--;
                    Search();
                    if (_chips.Count == 0) _nextAccess = nowMs + SearchEveryMs;
                }
                if (_chips.Count > 0) values = Join(_chips.SelectMany(Read));
            }
            finally { ports.Unlock(); }
        }

        if (values.Any(v => v is not null)) (_last, _lastSuccess) = (values, nowMs);
        else if (nowMs - _lastSuccess > KeepMs) _last = Nothing;
        return _last;
    }

    /// <summary>Starts over, for example after the PC wakes up.</summary>
    public void Reset()
    {
        _chips.Clear();
        _attemptsLeft = SearchAttempts;
        _nextAccess = long.MinValue;
        _sources = new byte[Count];
        _last = Nothing;
    }

    /// <summary>
    /// The name of a kind of input, null when it is not a temperature. The chip knows how a sensor is connected,
    /// but not what it measures. The numbers up to 0x7F are the same as in the nct6683 driver of Linux.
    /// </summary>
    public static string? SourceName(byte source) => source switch
    {
        0x01 => "Nuvoton",
        >= 0x02 and <= 0x07 => "Diode " + ValueText.Number((source - 0x02) % 3),
        >= 0x08 and <= 0x0A => "Thermistor " + ValueText.Number(source - 0x08 + 14),
        >= 0x0B and <= 0x18 => "Thermistor " + ValueText.Number(source - 0x0B),
        >= 0x20 and <= 0x27 => "CPU (PECI)",
        >= 0x28 and <= 0x2B => "DIMM " + ValueText.Number(source - 0x28),
        >= 0x30 and <= 0x33 => "Chipset",
        >= 0x34 and <= 0x37 => "DIMM " + ValueText.Number(source - 0x34),
        >= 0x38 and <= 0x3D => "SMBus " + ValueText.Number(source - 0x38),
        >= 0x3E and <= 0x41 => "DIMM " + ValueText.Number(source - 0x3E),
        >= 0x42 and <= 0x49 => "CPU (AMD TSI)",
        >= 0x50 and <= 0x57 => "Virtual " + ValueText.Number(source - 0x50),
        SystemSource => "System",
        CpuSocketSource => "CPU socket",
        ChipsetSource => "Chipset",
        >= AuxiliarySource and <= AuxiliarySource + 5 => "Auxiliary " + ValueText.Number(source - AuxiliarySource),
        _ => null,
    };

    private void Search()
    {
        _chipIds.Clear();
        var sources = new List<byte>();
        for (int slot = 0; slot < 2 && _chips.Count == 0; slot++)
        {
            Add(ports, slot);
            // Only boards with an ITE chip are known to have a second one with more sensors.
            if (slot == 0 && _chips is [IteChip] && second is not null && second.Lock())
            {
                try { Add(second, 1); }
                finally { second.Unlock(); }
            }
        }
        _sources = Join(sources);

        void Add(IBoardPorts access, int slot)
        {
            var chip = BoardChip.Find(access, slot, out int id);
            if (id != 0) _chipIds.Add(id);
            // Some chips answer in both slots.
            if (chip is null || _chips.Any(other => other.Address == chip.Address) || chip.ReadSources() is not { } inputs) return;
            _chips.Add(chip);
            sources.AddRange(inputs);
        }
    }

    /// <summary>The second chip has its own access, the first one is already locked.</summary>
    private double?[] Read(BoardChip chip)
    {
        if (chip.Ports == ports) return chip.ReadAll();
        if (!chip.Ports.Lock()) return [];
        try { return chip.ReadAll(); }
        finally { chip.Ports.Unlock(); }
    }

    private static T[] Join<T>(IEnumerable<T> inputs)
    {
        var all = new T[Count];
        foreach (var (index, input) in inputs.Take(Count).Index()) all[index] = input;
        return all;
    }
}
