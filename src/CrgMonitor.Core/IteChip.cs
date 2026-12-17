namespace CrgMonitor.Core;

/// <summary>ITE IT87xx, common on boards from Gigabyte. They do not tell what is connected to their inputs.</summary>
internal sealed class IteChip(IBoardPorts ports, ushort address, int id) : BoardChip(ports, address)
{
    private const byte FirstTemperature = 0x29, MakerRegister = 0x58;
    private const byte BankRegister = 0x06, BankBits = 0x60;
    private const byte KindRegister = 0x77, KindBits = 2, FirstTemperatureKind = 2;
    private const int InputsWithoutKind = 3, BankWaits = 5;

    private bool[] _isTemperature = [];

    public static bool IsKnown(int id) => InputCount(id) > 0;

    /// <summary>The firmware of some boards leaves these chips open, and closing them can make the computer hang.</summary>
    public static bool MustStayOpen(int id) => id is 0x8733 or 0x8790 or 0x8695;

    public override byte[]? ReadSources()
    {
        if (!IsInFirstBank() || Read(MakerRegister) is not (0x90 or 0x7F)) return null;
        int count = InputCount(id);
        int kinds = 0xFF;
        // The fourth to sixth input can be also a voltage.
        if (count == 6 && id is not (0x8655 or 0x8665))
        {
            if (Read(KindRegister) is not byte value) return null;
            kinds = value;
        }
        _isTemperature = [.. Enumerable.Range(0, count).Select(i => i < InputsWithoutKind || (kinds >> (i - InputsWithoutKind) * KindBits & 3) >= FirstTemperatureKind)];
        return new byte[count];
    }

    public override double?[] ReadAll()
    {
        var values = new double?[_isTemperature.Length];
        if (!IsInFirstBank()) return values;
        for (int i = 0; i < values.Length; i++)
            if (_isTemperature[i] && Read((byte)(FirstTemperature + i)) is byte celsius) values[i] = SensorDecoder.Board(celsius);
        return values;
    }

    /// <summary>
    /// The temperatures are only in the first bank. Most of these chips use the bank also for themselves, when something asks them
    /// over another bus, so it is never changed there. Two of them can stay in a different bank and need to be returned.
    /// </summary>
    private bool IsInFirstBank()
    {
        if (!HasBanks(id)) return true;
        for (int i = 0; i < BankWaits; i++)
        {
            if (i > 0) Thread.Sleep(1);
            if (Read(BankRegister) is not byte bank || bank == 0xFF) return false;
            if ((bank & BankBits) == 0) return true;
            if (id is 0x8655 or 0x8665) return Ports.Write((ushort)(Address + 5), BankRegister) && Ports.Write((ushort)(Address + 6), (byte)(bank & ~BankBits));
        }
        return false;
    }

    private static bool HasBanks(int id) => id is 0x8625 or 0x8655 or 0x8665 or 0x8686 or 0x8688 or 0x8689 or 0x8696 or 0x8698;

    private static int InputCount(int id) => id switch
    {
        0x8620 or 0x8628 or 0x8655 or 0x8665 or 0x8686 or 0x8688 or 0x8689 or 0x8696 or 0x8698 => 6,
        0x8622 => 4,
        0x8603 or 0x8606 or 0x8607 or 0x8613 or 0x8623 or 0x8625 or 0x8695 or 0x8705 or 0x8712 or 0x8716 or 0x8718 or 0x8720 or 0x8721 or 0x8726 or 0x8728
            or 0x8732 or 0x8733 or 0x8736 or 0x8738 or 0x8785 or 0x8771 or 0x8772 or 0x8781 or 0x8782 or 0x8783 or 0x8786 or 0x8790 => 3,
        0x8631 or 0x8638 => 2,
        _ => 0,
    };

    private byte? Read(byte register) => Ports.Write((ushort)(Address + 5), register) ? Ports.Read((ushort)(Address + 6)) : null;
}
