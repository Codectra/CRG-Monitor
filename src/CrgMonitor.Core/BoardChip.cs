namespace CrgMonitor.Core;

/// <summary>
/// A chip that measures temperatures on the motherboard. The same chip drives the fans and the pump, so the only things
/// ever written to it choose what to read. Everything here needs the bus to be locked.
/// </summary>
internal abstract class BoardChip(IBoardPorts ports, ushort address)
{
    private const byte DeviceSelect = 0x07, ChipId = 0x20, AddressRegister = 0x60;
    private const byte NuvotonKey = 0x87, NuvotonExit = 0xAA, NuvotonMonitor = 0x0B;
    private const byte LockRegister = 0x28, PortsLocked = 0x10;
    private const byte IteExit = 0x02, IteMonitor = 0x04;

    public IBoardPorts Ports => ports;

    public ushort Address => address;

    /// <summary>What is connected to each input, see BoardSensors.SourceName. Null when the chip does not answer as it should.</summary>
    public abstract byte[]? ReadSources();

    /// <summary>The temperatures in the same order, null where there is none.</summary>
    public abstract double?[] ReadAll();

    /// <summary>Looks for a chip behind one pair of configuration ports.</summary>
    /// <param name="id">The number of the chip also when it is not supported, 0 when there is none.</param>
    public static BoardChip? Find(IBoardPorts ports, int slot, out int id)
    {
        id = 0;
        if (!ports.SelectSlot(slot)) return null;
        var config = new Config(ports, slot);

        config.Send([NuvotonKey, NuvotonKey]);
        try
        {
            id = config.ReadId();
            if (id != 0 && !IteChip.IsKnown(id)) return OpenNuvoton(ports, config, id);
        }
        finally { config.Send([NuvotonExit]); }

        // An ITE chip that the firmware left open stays open and gets no keys.
        bool wasOpen = id != 0;
        if (!wasOpen) config.Send([0x87, 0x01, 0x55, slot == 0 ? (byte)0x55 : (byte)0xAA]);
        try
        {
            id = config.ReadId();
            return IteChip.IsKnown(id) ? OpenIte(ports, config, id) : null;
        }
        finally
        {
            // Whatever answered to the keys is closed, except for the second chip of a board, which can hang the computer when closed.
            // The number is read once more to be sure which chip it is.
            if (!wasOpen && id != 0 && slot == 0 && !IteChip.MustStayOpen(id) && config.ReadId() == id) config.Write(IteExit, IteExit);
            // A chip from another maker may have understood a part of the keys, this closes it.
            if (!wasOpen) config.Send([NuvotonExit]);
        }
    }

    private static BoardChip? OpenNuvoton(IBoardPorts ports, Config config, int id)
    {
        bool isNct668x = Nct668x.IsKnown(id);
        if (!isNct668x && !Nct677x.IsKnown(id) || !ports.AllowChipPorts()) return null;

        // Some firmware sets also the lowest bits of the address of the banked chips, which they ignore.
        ushort address = ReadAddress(config, NuvotonMonitor, ignored: isNct668x ? 0 : 7);
        if (address == 0) return null;
        if (isNct668x) return new Nct668x(ports, address);

        // The chip may hide its measuring ports until this bit is cleared. It has nothing to do with the fans.
        if (Nct677x.CanLockPorts(id))
        {
            byte options = config.Read(LockRegister) ?? 0xFF;
            if (options != 0xFF && (options & PortsLocked) != 0 && config.ReadId() == id) config.Write(LockRegister, (byte)(options & ~PortsLocked));
        }
        return new Nct677x(ports, address, id);
    }

    private static IteChip? OpenIte(IBoardPorts ports, Config config, int id)
    {
        if (!ports.AllowChipPorts()) return null;
        ushort address = ReadAddress(config, IteMonitor, ignored: 7);
        return address == 0 ? null : new IteChip(ports, address, id);
    }

    /// <summary>Zero when it makes no sense.</summary>
    private static ushort ReadAddress(Config config, byte device, int ignored)
    {
        if (!config.Write(DeviceSelect, device)) return 0;
        int address = config.ReadWord(AddressRegister);
        if (address != config.ReadWord(AddressRegister)) return 0;
        address &= ~ignored;
        return address >= 0x100 && (address & 0xF007) == 0 ? (ushort)address : (ushort)0;
    }

    /// <summary>The settings of a chip, reached through a pair of ports.</summary>
    private readonly struct Config(IBoardPorts ports, int slot)
    {
        private readonly ushort _port = slot == 0 ? (ushort)0x2E : (ushort)0x4E;

        public void Send(ReadOnlySpan<byte> keys)
        {
            foreach (byte key in keys) ports.Write(_port, key);
        }

        public byte? Read(byte register) => ports.Write(_port, register) ? ports.Read((ushort)(_port + 1)) : null;

        /// <summary>Zero when reading fails.</summary>
        public int ReadWord(byte register) => Read(register) is byte high && Read((byte)(register + 1)) is byte low ? high << 8 | low : 0;

        /// <summary>Zero when no chip answers.</summary>
        public int ReadId() => ReadWord(ChipId) is var id and not 0xFFFF ? id : 0;

        /// <summary>When the register cannot be chosen, the value must not end up in another one.</summary>
        public bool Write(byte register, byte value) => ports.Write(_port, register) && ports.Write((ushort)(_port + 1), value);
    }
}
