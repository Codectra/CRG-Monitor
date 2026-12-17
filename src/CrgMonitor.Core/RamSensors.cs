namespace CrgMonitor.Core;

/// <summary>
/// Finds the temperature sensors of DDR5 modules and reports the hottest one.
/// It cannot write to the modules: the only thing it gets is a function that reads.
/// </summary>
public sealed class RamSensors(RamSensors.ReadRegister read)
{
    /// <summary>Reads one or two bytes of a module register. Null when the module did not answer.</summary>
    public delegate int? ReadRegister(byte address, byte register, bool word);

    public const int SlotCount = 8;

    private const byte FirstAddress = 0x50, LastAddress = FirstAddress + SlotCount - 1;
    private const byte TypeRegister = 0x00, CapabilityRegister = 0x05, SensorConfigRegister = 0x1A, TemperatureRegister = 0x31;
    private const int HubWithSensor = 0x1851; // JEDEC type 5118, low byte first

    // The bus is slow and shared with programs that control RGB lights, and RAM warms up slowly.
    private const long ReadEveryMs = 10_000, SearchEveryMs = 60_000, KeepMs = 60_000;
    private const int SearchAttempts = 5;

    private readonly List<byte> _addresses = [];
    private int _attemptsLeft = SearchAttempts;
    private long _nextAccess = long.MinValue, _nextSearch = long.MinValue, _lastSuccess;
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
        foreach (byte address in _addresses) slots[address - FirstAddress] = Read(address);

        if (slots.Max() is double hottest) (_last, BySlot, _lastSuccess) = (hottest, slots, nowMs);
        else if (nowMs - _lastSuccess > KeepMs) (_last, BySlot) = (null, null);
        return _last;
    }

    /// <summary>Reads one module right away.</summary>
    public double? Read(byte address) =>
        read(address, TemperatureRegister, true) is int value ? SensorDecoder.Ddr5((ushort)value) : null;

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
        for (byte address = FirstAddress; address <= LastAddress; address++)
        {
            if (_addresses.Contains(address) || read(address, TypeRegister, true) != HubWithSensor) continue;
            bool hasSensor = read(address, CapabilityRegister, false) is int capability && (capability & 2) != 0;
            bool running = read(address, SensorConfigRegister, false) is int config && (config & 1) == 0;
            if (hasSensor && running) _addresses.Add(address);
        }
    }
}
