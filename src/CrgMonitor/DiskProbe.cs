using System.Text;

namespace CrgMonitor;

/// <summary>
/// Temperatures of NVMe disks as Windows reports them, without admin rights.
/// Other disks are left alone, because asking them could wake up a sleeping hard disk.
/// </summary>
internal sealed unsafe class DiskProbe
{
    private const long ReadEveryMs = 10_000;
    private const int MaxDisks = 16, BufferSize = 1024;
    private const uint ShareReadWrite = 3, OpenExisting = 3, QueryProperty = 0x2D1400, GetDeviceNumber = 0x2D1080;
    private const int DeviceProperty = 0, TemperatureProperty = 52, NvmeBus = 17;
    // Offsets in STORAGE_DEVICE_DESCRIPTOR and STORAGE_TEMPERATURE_DATA_DESCRIPTOR.
    private const int ModelOffset = 16, SerialOffset = 24, BusOffset = 28, SensorCount = 12, FirstTemperature = 26;

    private readonly int _system = SystemDisk();
    private long _nextRead = long.MinValue;

    /// <summary>The disk with Windows is the first one.</summary>
    public IReadOnlyList<(string Model, double? Celsius)> Last { get; private set; } = [];

    public void Update(long nowMs)
    {
        if (nowMs < _nextRead) return;
        _nextRead = nowMs + ReadEveryMs;
        var disks = new List<(string, string, double?, bool)>();
        for (int number = 0; number < MaxDisks; number++)
            if (Read(number) is var (model, serial, celsius)) disks.Add((model, serial, celsius, number == _system));
        Last = Order(disks);
    }

    /// <summary>Windows can number the disks differently after every start. Two disks of the same model must not swap their names.</summary>
    internal static (string Model, double? Celsius)[] Order(IEnumerable<(string Model, string Serial, double? Celsius, bool HasWindows)> disks) =>
        disks.OrderByDescending(disk => disk.HasWindows).ThenBy(disk => disk.Model, StringComparer.Ordinal).ThenBy(disk => disk.Serial, StringComparer.Ordinal)
            .Select(disk => (disk.Model, disk.Celsius)).ToArray();

    /// <summary>The number of the disk with Windows, or -1 when it is not on a single disk.</summary>
    internal static int SystemDisk()
    {
        nint volume = Native.CreateFileW($@"\\.\{Environment.SystemDirectory[..2]}", 0, ShareReadWrite, 0, OpenExisting, 0, 0);
        if (volume == -1) return -1;
        int* answer = stackalloc int[3]; // kind of device, number, partition
        bool known = Native.DeviceIoControl(volume, GetDeviceNumber, null, 0, answer, 3 * sizeof(int), out _, 0);
        Native.CloseHandle(volume);
        return known ? answer[1] : -1;
    }

    private static (string, string, double?)? Read(int number)
    {
        // Access 0 is enough for questions about the device and does not touch its data.
        nint device = Native.CreateFileW($@"\\.\PhysicalDrive{number}", 0, ShareReadWrite, 0, OpenExisting, 0, 0);
        if (device == -1) return null;
        try
        {
            byte* answer = stackalloc byte[BufferSize];
            var bytes = new ReadOnlySpan<byte>(answer, BufferSize);
            if (!Query(device, DeviceProperty, answer) || ParseDevice(bytes) is not var (model, serial)) return null;
            return (model, serial, Query(device, TemperatureProperty, answer) ? ParseTemperature(bytes) : null);
        }
        finally { Native.CloseHandle(device); }
    }

    /// <summary>Null for anything but an NVMe disk with a name.</summary>
    internal static (string Model, string Serial)? ParseDevice(ReadOnlySpan<byte> answer) =>
        BitConverter.ToInt32(answer[BusOffset..]) == NvmeBus && TextAt(answer, ModelOffset) is { Length: > 0 } model ? (model, TextAt(answer, SerialOffset)) : null;

    internal static double? ParseTemperature(ReadOnlySpan<byte> answer)
    {
        if (BitConverter.ToUInt16(answer[SensorCount..]) == 0) return null;
        short celsius = BitConverter.ToInt16(answer[FirstTemperature..]);
        return celsius is >= 1 and <= 125 ? celsius : null;
    }

    private static string TextAt(ReadOnlySpan<byte> answer, int offset)
    {
        int start = BitConverter.ToInt32(answer[offset..]);
        if (start <= 0 || start >= answer.Length) return "";
        var text = answer[start..];
        int end = text.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end < 0 ? text : text[..end]).Trim();
    }

    private static bool Query(nint device, int property, byte* answer)
    {
        new Span<byte>(answer, BufferSize).Clear();
        int* question = stackalloc int[3] { property, 0, 0 };
        return Native.DeviceIoControl(device, QueryProperty, question, 3 * sizeof(int), answer, BufferSize, out _, 0);
    }
}
