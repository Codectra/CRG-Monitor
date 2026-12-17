namespace CrgMonitor.Core;

/// <summary>
/// Finds the temperature sensors of memory modules and reports the hottest one. DDR5 has the sensor in the same chip
/// as the description of the module, DDR4 and DDR3 next to it and only in some modules.
/// It cannot write to the modules: the only thing it gets is a function that reads.
/// </summary>
public sealed class RamSensors(RamSensors.ReadRegister read)
{
    /// <summary>Reads one or two bytes of a module register. Null when the module did not answer.</summary>
    public delegate int? ReadRegister(byte address, byte register, bool word);

    public const int SlotCount = 8;

    private const byte FirstAddress = 0x50, FirstOlderSensor = 0x18;

    // DDR5
    private const byte TypeRegister = 0x00, CapabilityRegister = 0x05, SensorConfigRegister = 0x1A, TemperatureRegister = 0x31;
    private const int HubWithSensor = 0x1851; // JEDEC type 5118, low byte first

    // Older modules: bytes of the description, and registers of the sensor as defined by JEDEC JC-42.4
    private const byte MemoryKind = 2, Ddr3 = 0x0B, Ddr3SensorFlag = 32, Ddr4 = 0x0C, Ddr4SensorFlag = 14;
    private const byte OlderCapability = 0, OlderConfig = 1, OlderTemperature = 5, OlderManufacturer = 6;
    private const int CapabilityUnused = 0xFF00, ConfigUnusedOrOff = 0xF920;

    // The bus is slow and shared with programs that control RGB lights, and RAM warms up slowly.
    private const long ReadEveryMs = 10_000, SearchEveryMs = 60_000, KeepMs = 60_000;
    private const int SearchAttempts = 5;

    private readonly List<byte> _addresses = [];
    private int _attemptsLeft = SearchAttempts;
    private readonly long[] _readAt = new long[SlotCount];
    private long _nextAccess = long.MinValue, _nextSearch = long.MinValue;
    private double? _last;

    public IReadOnlyList<byte> Addresses => _addresses;

    /// <summary>The last temperatures by slot, null when there are none.</summary>
    public double?[]? BySlot { get; private set; }

    /// <summary>Call as often as you like, the bus is used only when a new reading is due.</summary>
    public double? Update(long nowMs)
    {
        if (nowMs < _nextAccess) return _last;
        // A module can be missed while another program uses the bus, so look for the rest a few more times.
        if (_attemptsLeft > 0 && nowMs >= _nextSearch)
        {
            _attemptsLeft--;
            _nextSearch = nowMs + SearchEveryMs;
            Search();
        }
        if (_addresses.Count == 0)
        {
            _nextAccess = _attemptsLeft > 0 ? _nextSearch : long.MaxValue;
            return null;
        }

        _nextAccess = nowMs + ReadEveryMs;
        var slots = new double?[SlotCount];
        foreach (byte address in _addresses)
        {
            int slot = address % SlotCount;
            if (Read(address) is double celsius) (slots[slot], _readAt[slot]) = (celsius, nowMs);
            else if (nowMs - _readAt[slot] <= KeepMs) slots[slot] = BySlot?[slot]; // Another program may be using the bus just now.
        }
        _last = slots.Max();
        BySlot = _last is null ? null : slots;
        return _last;
    }

    /// <summary>Reads one module right away.</summary>
    public double? Read(byte address)
    {
        if (address < FirstAddress) return ReadOlder(address, OlderTemperature) is int older ? SensorDecoder.Jc42((ushort)older) : null;
        return read(address, TemperatureRegister, true) is int value ? SensorDecoder.Ddr5((ushort)value) : null;
    }

    /// <summary>Starts over, for example after the PC wakes up.</summary>
    public void Reset()
    {
        _addresses.Clear();
        _attemptsLeft = SearchAttempts;
        _nextAccess = _nextSearch = long.MinValue;
        (_last, BySlot) = (null, null);
    }

    private void Search()
    {
        for (int slot = 0; slot < SlotCount; slot++)
        {
            byte module = (byte)(FirstAddress + slot), olderSensor = (byte)(FirstOlderSensor + slot);
            if (_addresses.Contains(module) || _addresses.Contains(olderSensor) || read(module, TypeRegister, true) is not int type) continue;
            if (type == HubWithSensor)
            {
                if (IsRunningHub(module)) _addresses.Add(module);
            }
            else if (SaysItHasSensor(module) && IsRunningOlderSensor(olderSensor)) _addresses.Add(olderSensor);
        }
    }

    private bool IsRunningHub(byte module) =>
        read(module, CapabilityRegister, false) is int capability && (capability & 2) != 0
        && read(module, SensorConfigRegister, false) is int config && (config & 1) == 0;

    private bool SaysItHasSensor(byte module)
    {
        byte? flagAt = read(module, MemoryKind, false) switch { Ddr3 => Ddr3SensorFlag, Ddr4 => Ddr4SensorFlag, _ => null };
        return flagAt is byte at && read(module, at, false) is int flag && (flag & 0x80) != 0;
    }

    private bool IsRunningOlderSensor(byte address) =>
        ReadOlder(address, OlderCapability) is int capability && (capability & CapabilityUnused) == 0
        && ReadOlder(address, OlderConfig) is int config && (config & ConfigUnusedOrOff) == 0
        && ReadOlder(address, OlderManufacturer) is not (null or 0 or 0xFFFF);

    /// <summary>These sensors send the high byte first, the opposite of what the bus does with words.</summary>
    private int? ReadOlder(byte address, byte register) =>
        read(address, register, true) is int word ? word >> 8 & 0xFF | (word & 0xFF) << 8 : null;
}
