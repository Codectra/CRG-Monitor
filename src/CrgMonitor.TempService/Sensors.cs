using CrgMonitor.Core;

namespace CrgMonitor.TempService;

/// <summary>Reads the temperature register of the processor. Only ever reads, never writes to hardware.</summary>
internal sealed class CpuSensor(IDriverModule module, CpuKind kind, string processor) : IDisposable
{
    private const ulong RyzenTemperature = 0x00059800, OlderAmdTemperature = 0xA4, LateApuTemperature = 0xD8200CA4;
    private const ulong IntelPackageStatus = 0x1B1, IntelTemperatureTarget = 0x1A2;
    private const long KeepMs = 5000;

    private double? _last;
    private long _lastSuccess;

    public CpuSensor() : this(NewModule(Processor.Kind), Processor.Kind, Processor.Name) { }

    public string? Problem { get; private set; }

    /// <summary>While another program holds the bus, the last value stays valid for a few seconds.</summary>
    public double? Read(long nowMs)
    {
        if (kind == CpuKind.Unsupported)
        {
            Problem = "Reading the temperature of this processor is not supported.";
            return null;
        }
        Span<ulong> value = [0], target = [0];
        var result = kind switch
        {
            CpuKind.Ryzen => module.Execute("ioctl_read_smn\0"u8, [RyzenTemperature], value),
            CpuKind.Intel => module.Execute("ioctl_read_msr\0"u8, [IntelPackageStatus], value),
            CpuKind.LateApu => module.Execute("ioctl_read_smu\0"u8, [LateApuTemperature], value),
            _ => module.Execute("ioctl_read_miscctl\0"u8, [0, OlderAmdTemperature], value),
        };
        if (kind == CpuKind.Intel && result == ModuleResult.Ok)
            result = module.Execute("ioctl_read_msr\0"u8, [IntelTemperatureTarget], target);
        Problem = module.Problem;
        if (result == ModuleResult.Busy) return nowMs - _lastSuccess <= KeepMs ? _last : null;
        if (result != ModuleResult.Ok)
        {
            module.Close();
            return _last = null;
        }
        _last = kind switch
        {
            CpuKind.Ryzen => SensorDecoder.Ryzen((uint)value[0], processor),
            CpuKind.Intel => SensorDecoder.Intel(value[0], target[0]),
            _ => SensorDecoder.OlderAmd((uint)value[0], indirect: kind == CpuKind.LateApu, coarse: kind == CpuKind.Fx),
        };
        _lastSuccess = nowMs;
        if (_last is null) Problem = $"The register returned an impossible value 0x{value[0]:X}.";
        return _last;
    }

    public void Reset()
    {
        module.Close();
        _last = null;
    }

    public void Dispose() => module.Dispose();

    internal static PawnIoModule NewModule(CpuKind kind) => kind switch
    {
        CpuKind.Intel => new("IntelMSR.bin", lockName: null), // the registers are inside the processor, not on a shared bus
        CpuKind.OlderAmd or CpuKind.Fx or CpuKind.LateApu => new("AMDFamily10.bin", @"Global\Access_PCI"),
        _ => new("AMDFamily17.bin", @"Global\Access_PCI"),
    };
}

/// <summary>Reads the temperatures of memory modules over the SMBus of the chipset. The transfer direction is always "read".</summary>
internal sealed class RamSensor : IDisposable
{
    private const ulong DirectionRead = 1, ByteTransfer = 2, WordTransfer = 3;

    private readonly IDriverModule _module;
    private readonly bool _isSupported;
    private bool _hadValue;

    public RamSensor() : this(NewModule(Processor.Vendor), Processor.Vendor != CpuVendor.Other) { }

    public RamSensor(IDriverModule module, bool isSupported) => (_module, _isSupported, Modules) = (module, isSupported, new(ReadRegister));

    public RamSensors Modules { get; }

    public string? Problem => _isSupported ? _module.Problem : "RAM temperature can be read only on boards with an AMD or Intel processor.";

    public double? Read(long nowMs)
    {
        if (!_isSupported || !_module.IsAvailable) return null;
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

    internal static PawnIoModule NewModule(CpuVendor vendor) =>
        new(vendor == CpuVendor.Intel ? "SmbusI801.bin" : "SmbusPIIX4.bin", @"Global\Access_SMBUS.HTP.Method");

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
internal sealed class BoardSensor : IDisposable
{
    private readonly IDriverModule _module;
    private readonly IDriverModule? _second;
    private readonly BoardSensors _sensors;
    private bool _hadValue;

    public BoardSensor() : this(NewModule(), NewModule()) { }

    /// <param name="second">The same module once more, opened only on boards with two chips.</param>
    public BoardSensor(IDriverModule module, IDriverModule? second = null) =>
        (_module, _second, _sensors) = (module, second, new(new Ports(module), second is null ? null : new Ports(second)));

    public string? Problem => _module.Problem;

    public byte[] Sources => _sensors.Sources.ToArray();

    public IReadOnlyList<int> ChipIds => _sensors.ChipIds;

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
        _second?.Close();
        _sensors.Reset();
    }

    public void Dispose()
    {
        _module.Dispose();
        _second?.Dispose();
    }

    internal static PawnIoModule NewModule() => new("LpcIO.bin", @"Global\Access_ISABUS.HTP.Method");

    private sealed class Ports(IDriverModule module) : IBoardPorts
    {
        public bool Lock() => module.Lock();

        public void Unlock() => module.Unlock();

        public bool SelectSlot(int slot) => Call("ioctl_select_slot\0"u8, [(ulong)slot], []);

        public bool AllowChipPorts() => Call("ioctl_find_bars\0"u8, [], []);

        public byte? Read(ushort port)
        {
            Span<ulong> value = [0];
            return Call("ioctl_pio_inb\0"u8, [port], value) ? (byte)value[0] : null;
        }

        public bool Write(ushort port, byte value) => Call("ioctl_pio_outb\0"u8, [port, value], []);

        private bool Call(ReadOnlySpan<byte> function, ReadOnlySpan<ulong> input, Span<ulong> output) =>
            module.Execute(function, input, output) == ModuleResult.Ok;
    }
}
