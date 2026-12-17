using CrgMonitor.Core;

namespace CrgMonitor.TempService;

/// <summary>Reads the Ryzen temperature register. Only ever reads, never writes to hardware.</summary>
internal sealed class CpuSensor(IDriverModule module, bool isRyzen, string processor) : IDisposable
{
    private const ulong TemperatureRegister = 0x00059800;
    private const long KeepMs = 5000;

    private double? _last;
    private long _lastSuccess;

    public CpuSensor() : this(new PawnIoModule("AMDFamily17.bin", @"Global\Access_PCI"), Processor.IsRyzen, Processor.Name) { }

    public string? Problem { get; private set; }

    /// <summary>While another program holds the bus, the last value stays valid for a few seconds.</summary>
    public double? Read(long nowMs)
    {
        if (!isRyzen)
        {
            Problem = "The processor is not an AMD Ryzen.";
            return null;
        }
        Span<ulong> value = [0];
        var result = module.Execute("ioctl_read_smn\0"u8, [TemperatureRegister], value);
        Problem = module.Problem;
        if (result == ModuleResult.Busy) return nowMs - _lastSuccess <= KeepMs ? _last : null;
        if (result != ModuleResult.Ok)
        {
            module.Close();
            return _last = null;
        }
        (_last, _lastSuccess) = (SensorDecoder.Ryzen((uint)value[0], processor), nowMs);
        if (_last is null) Problem = $"The register returned an impossible value 0x{value[0]:X}.";
        return _last;
    }

    public void Reset()
    {
        module.Close();
        _last = null;
    }

    public void Dispose() => module.Dispose();
}

/// <summary>Reads DDR5 temperatures over the SMBus of AMD chipsets. The transfer direction is always "read".</summary>
internal sealed class RamSensor : IDisposable
{
    private const ulong DirectionRead = 1, ByteTransfer = 2, WordTransfer = 3;

    private readonly IDriverModule _module;
    private readonly bool _isAmd;
    private bool _hadValue;

    public RamSensor() : this(new PawnIoModule("SmbusPIIX4.bin", @"Global\Access_SMBUS.HTP.Method"), Processor.IsAmd) { }

    public RamSensor(IDriverModule module, bool isAmd) => (_module, _isAmd, Modules) = (module, isAmd, new(ReadRegister));

    public RamSensors Modules { get; }

    public string? Problem => _isAmd ? _module.Problem : "RAM temperature can be read only on boards with an AMD processor.";

    public double? Read(long nowMs)
    {
        if (!_isAmd || !_module.IsAvailable) return null;
        double? celsius = Modules.Update(nowMs);
        // A long outage can mean that the driver was restarted, so open it again.
        if (_hadValue && celsius is null) Reset();
        _hadValue = celsius is not null;
        return celsius;
    }

    public void Reset()
    {
        _module.Close();
        Modules.Reset();
    }

    public void Dispose() => _module.Dispose();

    // A module that does not answer is normal (an empty slot), so a failure does not close the driver.
    private int? ReadRegister(byte address, byte register, bool word)
    {
        Span<ulong> output = stackalloc ulong[word ? 2 : 1];
        output.Clear();
        ReadOnlySpan<ulong> input = [address, DirectionRead, register, word ? WordTransfer : ByteTransfer, 0];
        return _module.Execute("ioctl_smbus_xfer\0"u8, input, output) == ModuleResult.Ok ? (int)output[0] : null;
    }
}

/// <summary>Reads the sensors connected to the motherboard, such as the water of a liquid cooler.</summary>
internal sealed class BoardSensor : IBoardPorts, IDisposable
{
    private readonly IDriverModule _module;
    private readonly BoardSensors _sensors;
    private bool _hadValue;

    public BoardSensor() : this(new PawnIoModule("LpcIO.bin", @"Global\Access_ISABUS.HTP.Method")) { }

    public BoardSensor(IDriverModule module) => (_module, _sensors) = (module, new(this));

    public string? Problem => _module.Problem;

    public byte[] Sources => _sensors.Sources.ToArray();

    /// <summary>Null when no sensor answers.</summary>
    public double?[]? Read(long nowMs)
    {
        var values = _sensors.Update(nowMs);
        bool hasValue = values.Any(v => v is not null);
        // A long outage can mean that the driver was restarted, so open it again.
        if (_hadValue && !hasValue) Reset();
        _hadValue = hasValue;
        return hasValue ? values : null;
    }

    public void Reset()
    {
        _module.Close();
        _sensors.Reset();
    }

    public void Dispose() => _module.Dispose();

    bool IBoardPorts.Lock() => _module.Lock();

    void IBoardPorts.Unlock() => _module.Unlock();

    bool IBoardPorts.SelectSlot(int slot) => Call("ioctl_select_slot\0"u8, [(ulong)slot], []);

    bool IBoardPorts.AllowChipPorts() => Call("ioctl_find_bars\0"u8, [], []);

    byte? IBoardPorts.Read(ushort port)
    {
        Span<ulong> value = [0];
        return Call("ioctl_pio_inb\0"u8, [port], value) ? (byte)value[0] : null;
    }

    bool IBoardPorts.Write(ushort port, byte value) => Call("ioctl_pio_outb\0"u8, [port, value], []);

    private bool Call(ReadOnlySpan<byte> function, ReadOnlySpan<ulong> input, Span<ulong> output) =>
        _module.Execute(function, input, output) == ModuleResult.Ok;
}
