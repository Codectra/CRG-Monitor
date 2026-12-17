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
    private const uint ShareReadWrite = 3, OpenExisting = 3, QueryProperty = 0x2D1400;
    private const int DeviceProperty = 0, TemperatureProperty = 52, NvmeBus = 17;
    // Offsets in STORAGE_DEVICE_DESCRIPTOR and STORAGE_TEMPERATURE_DATA_DESCRIPTOR.
    private const int ModelOffset = 16, BusOffset = 28, SensorCount = 12, FirstTemperature = 26;

    private long _nextRead = long.MinValue;

    public IReadOnlyList<(string Model, double Celsius)> Last { get; private set; } = [];

    public void Update(long nowMs)
    {
        if (nowMs < _nextRead) return;
        _nextRead = nowMs + ReadEveryMs;
        var disks = new List<(string, double)>();
        for (int number = 0; number < MaxDisks; number++)
            if (Read(number) is { } disk) disks.Add(disk);
        Last = disks;
    }

    private static (string, double)? Read(int number)
    {
        // Access 0 is enough for questions about the device and does not touch its data.
        nint device = Native.CreateFileW($@"\\.\PhysicalDrive{number}", 0, ShareReadWrite, 0, OpenExisting, 0, 0);
        if (device == -1) return null;
        try
        {
            byte* answer = stackalloc byte[BufferSize];
            if (!Query(device, DeviceProperty, answer) || *(int*)(answer + BusOffset) != NvmeBus) return null;
            int model = *(int*)(answer + ModelOffset);
            if (model is <= 0 or >= BufferSize) return null;
            var text = new ReadOnlySpan<byte>(answer + model, BufferSize - model);
            int end = text.IndexOf((byte)0);
            string name = Encoding.ASCII.GetString(end < 0 ? text : text[..end]).Trim();

            if (name.Length == 0 || !Query(device, TemperatureProperty, answer) || *(ushort*)(answer + SensorCount) == 0) return null;
            short celsius = *(short*)(answer + FirstTemperature);
            return celsius is >= 1 and <= 125 ? (name, celsius) : null;
        }
        finally { Native.CloseHandle(device); }
    }

    private static bool Query(nint device, int property, byte* answer)
    {
        new Span<byte>(answer, BufferSize).Clear();
        int* question = stackalloc int[3] { property, 0, 0 };
        return Native.DeviceIoControl(device, QueryProperty, question, 3 * sizeof(int), answer, BufferSize, out _, 0);
    }
}
