/// <summary>
/// Behaves like a Nuvoton NCT668x and fails the test on any write that could change the board.
/// The same chip drives the fans and the pump.
/// </summary>
internal sealed class FakeBoard : IBoardPorts
{
    private const byte MonitorDevice = 0x0B;

    public int Slot = 0, ChipId = 0xD441, Address = 0x0A20;
    public bool Available = true, PageTaken;
    public int Searches, Reads;
    public readonly Dictionary<int, byte> Registers = [];

    private int _selected = -1, _keys, _configIndex, _device, _page = 0xFF, _index;
    private bool _locked, _config, _allowed;

    public bool ConfigOpen => _config;
    public bool Locked => _locked;
    public int Page => _page;

    public FakeBoard Set(int sensor, double celsius)
    {
        int halves = (int)(celsius * 2);
        Registers[0x100 + sensor * 2] = (byte)(halves >> 1);
        Registers[0x101 + sensor * 2] = (byte)((halves & 1) << 7);
        return this;
    }

    public bool Lock() => Available && (_locked = true);

    public void Unlock() => _locked = false;

    public bool SelectSlot(int slot)
    {
        Assert.True(_locked);
        (_selected, _allowed) = (slot, false);
        if (slot == 0) Searches++;
        return true;
    }

    public bool AllowChipPorts()
    {
        Assert.True(_config);
        return _allowed = true;
    }

    public byte? Read(ushort port)
    {
        Assert.True(_locked);
        int config = ConfigPort;
        if (port == config + 1) return _config ? ConfigValue() : (byte)0xFF;
        Assert.True(_allowed);
        if (port == Address + 4) return (byte)_page;
        Assert.Equal(Address + 6, port);
        Reads++;
        return Registers.GetValueOrDefault(_page << 8 | _index);
    }

    public bool Write(ushort port, byte value)
    {
        Assert.True(_locked);
        int config = ConfigPort;
        if (port == config)
        {
            if (value == 0xAA) _config = false;
            else if (!_config) _config = value == 0x87 && ++_keys % 2 == 0 && _selected == Slot;
            else _configIndex = value;
            return true;
        }
        if (port == config + 1)
        {
            Assert.True(_configIndex == 7 && value == MonitorDevice, "Only the logical device may be selected.");
            _device = value;
            return true;
        }
        Assert.True(_allowed);
        if (port == Address + 4) (_page, PageTaken) = (value, false);
        else if (port == Address + 5) _index = value;
        else Assert.Fail($"Forbidden write to port {port:X}.");
        return true;
    }

    public void TakePage() => _page = 0x03;

    private int ConfigPort => _selected == 0 ? 0x2E : 0x4E;

    private byte ConfigValue() => _configIndex switch
    {
        0x20 => (byte)(ChipId >> 8),
        0x21 => (byte)ChipId,
        0x60 when _device == MonitorDevice => (byte)(Address >> 8),
        0x61 when _device == MonitorDevice => (byte)Address,
        _ => 0,
    };
}
