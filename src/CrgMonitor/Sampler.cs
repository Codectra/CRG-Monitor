using CrgMonitor.Core;

namespace CrgMonitor;

/// <param name="Sensors">Every temperature that can be read right now.</param>
/// <param name="Gpu">The name of the graphics whose load and temperature are measured.</param>
internal sealed record Snapshot(double? CpuLoad, double? GpuLoad, double? RamLoad, SensorReading[] Sensors, string? Gpu = null)
{
    public double? Temperature(string id)
    {
        foreach (var reading in Sensors)
            if (reading.Id == id) return reading.Celsius;
        return null;
    }
}

/// <summary>
/// Measures on its own thread, so a slow driver can never freeze the strip or the taskbar.
/// A source that fails yields no value and never affects the others.
/// </summary>
internal sealed unsafe class Sampler : IDisposable
{
    private const int FirstSampleMs = 500;
    private const uint FileMapRead = 4;

    private readonly Action<Snapshot> _onSample;
    private readonly AutoResetEvent _wake = new(false);
    private readonly GpuProbe _gpu = new();
    private readonly DiskProbe _disks = new();
    private readonly Thread _thread;
    private volatile bool _reset, _stop;
    private volatile int _intervalMs;
    private CpuTimes? _cpuTimes;
    private readonly string _section;
    private nint _tempMapping;
    private byte* _tempView;

    /// <param name="section">The shared memory of the temperature service.</param>
    public Sampler(int intervalMs, Action<Snapshot> onSample, string section = TemperatureFrame.SectionName)
    {
        (_intervalMs, _onSample, _section) = (intervalMs, onSample, section);
        _thread = new Thread(Run, 256 * 1024) { IsBackground = true, Name = "Sampler" };
        _thread.Start();
    }

    public int IntervalMs
    {
        set
        {
            if (value == _intervalMs) return;
            _intervalMs = value;
            _wake.Set();
        }
    }

    /// <summary>Discards all baselines, for example after the PC wakes up.</summary>
    public void RequestReset()
    {
        _reset = true;
        _wake.Set();
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        _thread.Join(2000);
    }

    private void Run()
    {
        // The first reading only sets the baselines, so the second one follows soon.
        Sample();
        int wait = FirstSampleMs;
        while (true)
        {
            bool woken = _wake.WaitOne(wait);
            if (_stop) break;
            if (_reset)
            {
                _reset = false;
                _cpuTimes = null;
                Guard(() => { _gpu.Reset(); return null; });
                Sample();
                wait = FirstSampleMs;
                continue;
            }
            // After a change of the interval only wait again. Loads measured over a few milliseconds would be nonsense.
            if (!woken) _onSample(Sample());
            wait = _intervalMs;
        }
        _gpu.Dispose();
        CloseTemperature();
    }

    private Snapshot Sample()
    {
        (double? Load, double? Temperature, string? Name) gpu = default;
        Guard(() => { gpu = _gpu.Read(); return null; });
        Temperatures service = default;
        Guard(() => { service = ReadService(); return null; });
        Guard(() => { _disks.Update(Environment.TickCount64); return null; });
        return new(Guard(ReadCpu), gpu.Load, Guard(ReadRam), SensorId.Collect(service, gpu.Temperature, _disks.Last), gpu.Name);
    }

    private static double? Guard(Func<double?> read)
    {
        try { return read(); }
        catch (Exception e)
        {
            ErrorLog.Write(e);
            return null;
        }
    }

    private double? ReadCpu()
    {
        if (!Native.GetSystemTimes(out ulong idle, out ulong kernel, out ulong user)) return null;
        var now = new CpuTimes(idle, kernel, user);
        double? load = _cpuTimes is CpuTimes prev ? LoadMath.CpuPercent(prev, now) : null;
        _cpuTimes = now;
        return load;
    }

    private static double? ReadRam()
    {
        var status = new MemoryStatusEx { Length = sizeof(MemoryStatusEx) };
        if (!Native.GlobalMemoryStatusEx(ref status) || status.TotalPhys == 0) return null;
        return 100.0 * (status.TotalPhys - status.AvailPhys) / status.TotalPhys;
    }

    /// <summary>Temperatures other than those of the GPU and disks come from the service, because reading them needs admin rights.</summary>
    private Temperatures ReadService()
    {
        if (_tempView == null)
        {
            _tempMapping = Native.OpenFileMappingW(FileMapRead, false, _section);
            if (_tempMapping == 0) return default;
            // Zero maps everything there is. An older service has a shorter frame, but Windows maps whole pages and the rest is zero.
            _tempView = Native.MapViewOfFile(_tempMapping, FileMapRead, 0, 0, 0);
            if (_tempView == null)
            {
                CloseTemperature();
                return default;
            }
        }
        return TemperatureFrame.Read(new ReadOnlySpan<byte>(_tempView, TemperatureFrame.Size), Environment.TickCount64);
    }

    private void CloseTemperature()
    {
        if (_tempView != null) Native.UnmapViewOfFile(_tempView);
        if (_tempMapping != 0) Native.CloseHandle(_tempMapping);
        _tempView = null;
        _tempMapping = 0;
    }
}
