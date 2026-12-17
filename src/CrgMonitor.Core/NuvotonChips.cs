namespace CrgMonitor.Core;

/// <summary>Nuvoton NCT6683, NCT6686 and NCT6687. They describe each of their inputs.</summary>
internal sealed class Nct668x(IBoardPorts ports, ushort address) : BoardChip(ports, address)
{
    private const ushort FirstTemperature = 0x100, FirstSource = 0x1A0;
    private const byte SourceMask = 0x7F;
    private const byte PageFree = 0xFF;
    private const int PageWaits = 5;

    private byte[] _sources = [];

    public static bool IsKnown(int id) => (id & 0xFFF0) is 0xC730 or 0xD440 or 0xD590;

    /// <summary>The same registers can hold voltages, so a temperature is only what the chip marks as one.</summary>
    public override byte[]? ReadSources()
    {
        ushort page = WaitForPage();
        var sources = new byte[BoardSensors.Count];
        for (int i = 0; i < sources.Length; i++)
        {
            if (ReadRegister(page, (ushort)(FirstSource + i)) is not byte source) return null;
            sources[i] = (byte)(source & SourceMask);
        }
        return _sources = sources;
    }

    public override double?[] ReadAll()
    {
        ushort page = WaitForPage();
        bool described = _sources.Any(source => BoardSensors.SourceName(source) is not null);
        var values = new double?[_sources.Length];
        for (int i = 0; i < values.Length; i++)
        {
            if (described && BoardSensors.SourceName(_sources[i]) is null) continue;
            var register = (ushort)(FirstTemperature + i * 2);
            if (ReadRegister(page, register) is byte whole && ReadRegister(page, (ushort)(register + 1)) is byte half)
                values[i] = SensorDecoder.Board(whole, half);
        }
        return values;
    }

    private ushort WaitForPage()
    {
        ushort page = (ushort)(Address + 4);
        // Another program may be in the middle of a reading. If it never finishes, take the page over, as other tools do.
        for (int i = 0; i < PageWaits && Ports.Read(page) != PageFree; i++) Thread.Sleep(1);
        return page;
    }

    private byte? ReadRegister(ushort page, ushort register)
    {
        bool chosen = Ports.Write(page, PageFree)
            && Ports.Write(page, (byte)(register >> 8))
            && Ports.Write((ushort)(page + 1), (byte)register);
        byte? value = chosen ? Ports.Read((ushort)(page + 2)) : null;
        Ports.Write(page, PageFree);
        return value;
    }
}

/// <summary>
/// Nuvoton NCT6775 to NCT6799, the most common chips on boards from ASUS, ASRock and MSI. Their registers are in banks.
/// The register that chooses the bank is the only one this class writes to.
/// </summary>
internal sealed class Nct677x(IBoardPorts ports, ushort address, int id) : BoardChip(ports, address)
{
    private const byte BankRegister = 0x4E;
    private const ushort MakerHigh = 0x804F, MakerLow = 0x004F;
    private const int Nuvoton = 0x5CA3, Nct6701 = 0xD806;
    private const int UnknownBank = -1;

    /// <summary>Every input has its own register since NCT6779.</summary>
    private static readonly (ushort Register, byte Source)[] Inputs =
    [
        (0x490, BoardSensors.SystemSource), (0x491, BoardSensors.CpuSocketSource),
        (0x492, BoardSensors.AuxiliarySource), (0x493, BoardSensors.AuxiliarySource + 1),
        (0x494, BoardSensors.AuxiliarySource + 2), (0x495, BoardSensors.AuxiliarySource + 3),
        (0x401, BoardSensors.ChipsetSource),
        (0x496, BoardSensors.AuxiliarySource + 4), // since NCT6798
        (0x4A2, BoardSensors.AuxiliarySource + 5), // since NCT6799
    ];

    /// <summary>In the older ones the firmware chooses which input each register shows.</summary>
    private static readonly (ushort Register, ushort Selector)[] SelectedInputs =
        [(0x027, 0x621), (0x073, 0x100), (0x075, 0x200), (0x077, 0x300), (0x150, 0x622), (0x250, 0x623), (0x62B, 0x624), (0x62C, 0x625), (0x62D, 0x626)];

    private (ushort Register, byte Source)[] _inputs = [];
    private int _bank = UnknownBank;

    public static bool IsKnown(int id) => IsOlder(id) || InputCount(id) > 0;

    /// <summary>Since NCT6791 the chip can hide its measuring ports.</summary>
    public static bool CanLockPorts(int id) => !IsOlder(id) && (id & 0xFFF8) != 0xC560;

    public override byte[]? ReadSources()
    {
        try
        {
            // NCT6701 is not known to have the number of its maker, so it only has to answer something.
            bool answers = id == Nct6701
                ? Inputs.Any(input => Read(input.Register) is not (null or 0xFF))
                : (Read(MakerHigh) << 8 | Read(MakerLow)) == Nuvoton;
            if (!answers) return null;
            _inputs = IsOlder(id) ? FindSelectedInputs() : Inputs[..InputCount(id)];
            return _inputs.Length == 0 ? null : [.. _inputs.Select(input => input.Source)];
        }
        finally { Finish(); }
    }

    public override double?[] ReadAll()
    {
        var values = new double?[_inputs.Length];
        try
        {
            for (int i = 0; i < values.Length; i++)
                if (Read(_inputs[i].Register) is byte celsius) values[i] = SensorDecoder.Board(celsius);
        }
        finally { Finish(); }
        return values;
    }

    private static bool IsOlder(int id) => (id & 0xFFF8) is 0xB470 or 0xC330; // NCT6775, NCT6776

    private static int InputCount(int id) => (id & 0xFFF8) switch
    {
        0xC560 or 0xC800 or 0xC910 or 0xD120 or 0xD350 or 0xD420 or 0xD450 => 7, // NCT6779, 6791, 6792, 6793, 6795, 6796, 6797
        0xD428 => id == 0xD42A ? 7 : 8, // NCT6796D-R, NCT6798
        0xD800 => 9, // NCT6799, NCT6701
        _ => 0,
    };

    private (ushort, byte)[] FindSelectedInputs()
    {
        var chosen = SelectedInputs.Select(input => (input.Register, Number: Read(input.Selector) & 0x1F)).ToArray();
        var inputs = new List<(ushort, byte)>();
        foreach (var (number, source) in (ReadOnlySpan<(int, byte)>)[(1, BoardSensors.SystemSource), (2, BoardSensors.CpuSocketSource), (3, BoardSensors.AuxiliarySource)])
            if (chosen.FirstOrDefault(input => input.Number == number).Register is > 0 and var register) inputs.Add((register, source));
        return [.. inputs];
    }

    private byte? Read(ushort register) =>
        SelectBank((byte)(register >> 8)) && Ports.Write((ushort)(Address + 5), (byte)register) ? Ports.Read((ushort)(Address + 6)) : null;

    /// <summary>The firmware may use the chip without any lock, so the bank is written only when it has to change.</summary>
    private bool SelectBank(byte bank)
    {
        if (_bank == bank) return true;
        bool chosen = Ports.Write((ushort)(Address + 5), BankRegister) && Ports.Write((ushort)(Address + 6), bank);
        _bank = chosen ? bank : UnknownBank;
        return chosen;
    }

    /// <summary>Leaves the first bank chosen. Until the next reading another program may choose a different one.</summary>
    private void Finish()
    {
        SelectBank(0);
        _bank = UnknownBank;
    }
}
