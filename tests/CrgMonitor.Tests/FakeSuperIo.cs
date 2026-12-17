internal enum ChipKeys { Nuvoton, Ite, Smsc }

/// <summary>
/// Behaves like a board with up to two chips whose registers are in banks, and fails the test on any write that could
/// change the board. Each instance allows the ports of one chip at a time, as the driver does.
/// </summary>
internal sealed class FakeSuperIo(params FakeSuperIo.Chip?[] slots) : IBoardPorts
{
    public sealed class Chip(int id, ushort address = 0x0290)
    {
        public readonly int Id = id;
        public readonly ushort Address = address;
        public readonly Dictionary<int, byte> Registers = [];
        public ChipKeys OpenedBy = id >> 8 is >= 0x86 and <= 0x87 ? ChipKeys.Ite : ChipKeys.Nuvoton;
        public bool IsOpen, PortsLocked;
        /// <summary>Closing it would break the board. The same goes for any ITE chip in the second slot.</summary>
        public bool MustStayOpen => Id is 0x8733 or 0x8695 or 0x8790;
        public int Reads, Bank, BankWrites;
        internal int ConfigIndex, Device, Index;
        internal readonly List<byte> Keys = [];

        public bool IsIte => OpenedBy == ChipKeys.Ite;

        public Chip Set(int register, int value)
        {
            Registers[register] = (byte)value;
            return this;
        }

        /// <summary>The numbers that its maker stores in it.</summary>
        public Chip Signed() => IsIte ? Set(0x58, 0x90) : Set(0x804F, 0x5C).Set(0x004F, 0xA3);

        internal bool HasBanks => !IsIte || Id is 0x8625 or 0x8655 or 0x8665 or 0x8686 or 0x8688 or 0x8689 or 0x8696 or 0x8698;
        /// <summary>In the others the chip itself uses the bank too, for its access from another bus.</summary>
        internal bool MayChooseBank => !IsIte || Id is 0x8655 or 0x8665;
        internal byte BankIndex => IsIte ? (byte)0x06 : (byte)0x4E;
        internal byte BankValue => IsIte ? (byte)(0x11 | Bank << 5) : (byte)Bank;
    }

    private Chip? _selected, _allowed;
    private int _slot;
    private bool _locked;

    public int Searches, ConfigWrites, Operations;
    /// <summary>Numbers of the port operations that the driver refuses, or that read a byte as if nobody answered.</summary>
    public int Refused = -1, Unanswered = -1;
    public bool Locked => _locked;

    public bool Lock() => _locked = true;

    public void Unlock() => _locked = false;

    public bool SelectSlot(int slot)
    {
        Assert.True(_locked);
        (_slot, _allowed) = (slot, null);
        _selected = slots.ElementAtOrDefault(slot);
        if (slot == 0) Searches++;
        return true;
    }

    public bool AllowChipPorts()
    {
        Assert.True(_selected!.IsOpen);
        _allowed = _selected;
        return true;
    }

    public byte? Read(ushort port)
    {
        Assert.True(_locked);
        int operation = Operations++;
        if (operation == Refused) return null;
        if (operation == Unanswered) return 0xFF;
        if (port == ConfigPort + 1) return _selected is { IsOpen: true } chip ? Config(chip) : (byte)0xFF;
        Assert.NotNull(_allowed);
        Assert.Equal(_allowed.Address + 6, port);
        if (_allowed.PortsLocked) return 0xFF;
        _allowed.Reads++;
        if (_allowed.HasBanks && _allowed.Index == _allowed.BankIndex) return _allowed.BankValue;
        return _allowed.Registers.GetValueOrDefault(_allowed.Bank << 8 | _allowed.Index);
    }

    public bool Write(ushort port, byte value)
    {
        Assert.True(_locked);
        if (Operations++ == Refused) return false;
        if (port == ConfigPort) WriteIndex(value);
        else if (port == ConfigPort + 1) WriteConfig(value);
        else WriteMonitor(port, value);
        return true;
    }

    private int ConfigPort => _slot == 0 ? 0x2E : 0x4E;

    private void WriteIndex(byte value)
    {
        if (_selected is not { } chip) return;
        chip.ConfigIndex = value;
        if (!chip.IsIte && value == 0xAA) chip.IsOpen = false;
        if (chip.IsOpen) return;
        chip.Keys.Add(value);
        byte[] keys = chip.OpenedBy switch
        {
            ChipKeys.Ite => [0x87, 0x01, 0x55, _slot == 0 ? (byte)0x55 : (byte)0xAA],
            ChipKeys.Smsc => [0x55],
            _ => [0x87, 0x87],
        };
        if (!chip.Keys.TakeLast(keys.Length).SequenceEqual(keys)) return;
        chip.IsOpen = true;
        chip.Keys.Clear();
    }

    private void WriteConfig(byte value)
    {
        if (_selected is not { IsOpen: true } chip) return;
        switch (chip.ConfigIndex)
        {
            case 0x07:
                Assert.Equal(chip.IsIte ? 0x04 : 0x0B, value);
                chip.Device = value;
                break;
            case 0x28 when chip.OpenedBy == ChipKeys.Nuvoton && chip.PortsLocked:
                Assert.Equal(0x45, value); // only the one bit may change
                chip.PortsLocked = false;
                ConfigWrites++;
                break;
            case 0x02 when chip.OpenedBy != ChipKeys.Nuvoton:
                Assert.Equal(0x02, value);
                Assert.False(chip.MustStayOpen || _slot == 1, "This chip must stay open.");
                if (chip.IsIte) chip.IsOpen = false;
                break;
            default:
                Assert.Fail($"Forbidden write to setting {chip.ConfigIndex:X}.");
                break;
        }
    }

    private void WriteMonitor(ushort port, byte value)
    {
        Assert.NotNull(_allowed);
        if (port == _allowed.Address + 5)
        {
            _allowed.Index = value;
            return;
        }
        Assert.Equal(_allowed.Address + 6, port);
        Assert.True(_allowed.MayChooseBank && _allowed.Index == _allowed.BankIndex, $"Forbidden write to register {_allowed.Index:X}.");
        if (_allowed.IsIte) Assert.Equal(_allowed.BankValue & 0x9F, value);
        _allowed.Bank = _allowed.IsIte ? value >> 5 & 3 : value;
        _allowed.BankWrites++;
    }

    private static byte Config(Chip chip) => chip.ConfigIndex switch
    {
        0x20 => (byte)(chip.Id >> 8),
        0x21 => (byte)chip.Id,
        0x28 => (byte)(chip.PortsLocked ? 0x55 : 0x45),
        0x60 when chip.Device == (chip.IsIte ? 0x04 : 0x0B) => (byte)(chip.Address >> 8),
        0x61 when chip.Device == (chip.IsIte ? 0x04 : 0x0B) => (byte)chip.Address,
        _ => 0,
    };
}
