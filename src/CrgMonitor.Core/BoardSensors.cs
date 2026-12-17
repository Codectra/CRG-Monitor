namespace CrgMonitor.Core;

/// <summary>Access to the I/O ports of the motherboard chip. Everything happens between Lock and Unlock.</summary>
public interface IBoardPorts
{
    /// <summary>Takes the lock that monitoring tools share. False when the bus is busy or not available.</summary>
    bool Lock();
    void Unlock();
    /// <summary>Slot 0 is configured through ports 0x2E and 0x2F, slot 1 through 0x4E and 0x4F.</summary>
    bool SelectSlot(int slot);
    /// <summary>Lets the driver find the address of the opened chip and allow its ports.</summary>
    bool AllowChipPorts();
    byte? Read(ushort port);
    bool Write(ushort port, byte value);
}

/// <summary>
/// Reads the temperature sensors connected to the motherboard, for example the water of a liquid cooler.
/// Supports the Nuvoton NCT6683, NCT6686 and NCT6687 chips. The same chip drives the fans and the pump,
/// so this class writes only to ports that choose what to read, never to the one that changes a value.
/// </summary>
public sealed class BoardSensors(IBoardPorts ports)
{
    public const int Count = 11;

    private const byte EnterConfig = 0x87, ExitConfig = 0xAA;
    private const byte DeviceSelect = 0x07, ChipId = 0x20, AddressRegister = 0x60, MonitorDevice = 0x0B;
    private const ushort FirstTemperature = 0x100, FirstSource = 0x1A0;
    private const byte SourceMask = 0x7F;
    private const byte PageFree = 0xFF;
    private const int PageWaits = 5;

    private const long ReadEveryMs = 2000, SearchEveryMs = 60_000, KeepMs = 10_000;
    private const int SearchAttempts = 5;

    private static readonly double?[] Nothing = new double?[Count];

    private double?[] _last = Nothing;
    private byte[] _sources = new byte[Count];
    private ushort _address;
    private int _attemptsLeft = SearchAttempts;
    private long _nextAccess = long.MinValue, _lastSuccess;

    /// <summary>What is connected to each input as the chip describes it, see SourceName. All zeros when it does not say.</summary>
    public IReadOnlyList<byte> Sources => _sources;

    /// <summary>Call as often as you like, the bus is used only when a new reading is due.</summary>
    public double?[] Update(long nowMs)
    {
        if (nowMs < _nextAccess || _address == 0 && _attemptsLeft == 0) return _last;
        _nextAccess = nowMs + ReadEveryMs;

        double?[] values = Nothing;
        if (ports.Lock())
        {
            try
            {
                if (_address == 0)
                {
                    _attemptsLeft--;
                    _address = FindChip();
                    if (_address != 0 && !ReadSources()) _address = 0;
                    if (_address == 0) _nextAccess = nowMs + SearchEveryMs;
                }
                if (_address != 0) values = ReadAll();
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
        _address = 0;
        _attemptsLeft = SearchAttempts;
        _nextAccess = long.MinValue;
        _sources = new byte[Count];
        _last = Nothing;
    }

    /// <summary>
    /// The name of a kind of input, null when it is not a temperature. The chip knows how a sensor is connected,
    /// but not what it measures. The numbers are the same as in the nct6683 driver of Linux.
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
        _ => null,
    };

    private ushort FindChip()
    {
        for (int slot = 0; slot < 2; slot++)
        {
            if (!ports.SelectSlot(slot)) continue;
            ushort config = slot == 0 ? (ushort)0x2E : (ushort)0x4E;
            ports.Write(config, EnterConfig);
            ports.Write(config, EnterConfig);
            try
            {
                if ((ReadConfig(config, ChipId) & 0xFFF0) is not (0xC730 or 0xD440 or 0xD590) || !ports.AllowChipPorts()) continue;
                ports.Write(config, DeviceSelect);
                ports.Write((ushort)(config + 1), MonitorDevice);
                int address = ReadConfig(config, AddressRegister);
                if (address >= 0x100 && (address & 0xF007) == 0 && address == ReadConfig(config, AddressRegister)) return (ushort)address;
            }
            finally { ports.Write(config, ExitConfig); }
        }
        return 0;
    }

    private int ReadConfig(ushort config, byte register) => ReadConfigByte(config, register) << 8 | ReadConfigByte(config, (byte)(register + 1));

    private byte ReadConfigByte(ushort config, byte register)
    {
        ports.Write(config, register);
        return ports.Read((ushort)(config + 1)) ?? 0;
    }

    /// <summary>The same registers can hold voltages, so a temperature is only what the chip marks as one.</summary>
    private bool ReadSources()
    {
        ushort page = WaitForPage();
        var sources = new byte[Count];
        for (int i = 0; i < Count; i++)
        {
            if (ReadRegister(page, (ushort)(FirstSource + i)) is not byte source) return false;
            sources[i] = (byte)(source & SourceMask);
        }
        _sources = sources;
        return true;
    }

    private ushort WaitForPage()
    {
        ushort page = (ushort)(_address + 4);
        // Another program may be in the middle of a reading. If it never finishes, take the page over, as other tools do.
        for (int i = 0; i < PageWaits && ports.Read(page) != PageFree; i++) Thread.Sleep(1);
        return page;
    }

    private double?[] ReadAll()
    {
        ushort page = WaitForPage();
        bool described = _sources.Any(source => SourceName(source) is not null);
        var values = new double?[Count];
        for (int i = 0; i < Count; i++)
        {
            if (described && SourceName(_sources[i]) is null) continue;
            var register = (ushort)(FirstTemperature + i * 2);
            if (ReadRegister(page, register) is byte whole && ReadRegister(page, (ushort)(register + 1)) is byte half)
                values[i] = SensorDecoder.Board(whole, half);
        }
        return values;
    }

    private byte? ReadRegister(ushort page, ushort register)
    {
        bool chosen = ports.Write(page, PageFree)
            && ports.Write(page, (byte)(register >> 8))
            && ports.Write((ushort)(page + 1), (byte)register);
        byte? value = chosen ? ports.Read((ushort)(page + 2)) : null;
        ports.Write(page, PageFree);
        return value;
    }
}
