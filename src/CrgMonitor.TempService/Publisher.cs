using CrgMonitor.Core;

namespace CrgMonitor.TempService;

/// <summary>Writes the temperatures into shared memory that signed-in users can only read.</summary>
internal sealed unsafe class Publisher : IDisposable
{
    /// <summary>Of the system and of administrators, one of which this program always is, and of signed-in users, who can only read.</summary>
    internal const string Rights = "D:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GR;;;IU)";

    private readonly CpuSensor _cpu;
    private readonly RamSensor _ram;
    private readonly BoardSensor _board;
    private readonly nint _mapping;
    private readonly byte* _view;
    private volatile bool _reopen;

    /// <param name="section">Name of the shared memory.</param>
    public Publisher(string section, CpuSensor cpu, RamSensor ram, BoardSensor board)
    {
        (_cpu, _ram, _board) = (cpu, ram, board);
        _mapping = ServiceNative.WithSecurity(Rights,
            security => ServiceNative.CreateFileMappingW(-1, security, ServiceNative.PageReadWrite, 0, TemperatureFrame.Size, section));
        _view = _mapping == 0 ? null : ServiceNative.MapViewOfFile(_mapping, ServiceNative.FileMapWrite, 0, 0, TemperatureFrame.Size);
        if (_view != null) return;
        Dispose();
        throw new InvalidOperationException("Cannot create the shared memory.");
    }

    /// <summary>Drivers lose their state while the PC sleeps. Can be called from any thread.</summary>
    public void ReopenSensors() => _reopen = true;

    /// <summary>Publishes until stopped. Then the temperatures disappear at once.</summary>
    public void Run(WaitHandle stop, int intervalMs)
    {
        var frame = new Span<byte>(_view, TemperatureFrame.Size);
        do
        {
            if (_reopen)
            {
                _reopen = false;
                _cpu.Reset();
                _ram.Reset();
                _board.Reset();
            }
            long now = Environment.TickCount64;
            var values = new Temperatures(_cpu.Read(now), _ram.Read(now), _board.Read(now), _ram.Modules.BySlot, _board.Sources);
            TemperatureFrame.Write(frame, values, Environment.TickCount64, State(values));
        }
        while (!stop.WaitOne(intervalMs));
        TemperatureFrame.Write(frame, default, Environment.TickCount64);
    }

    /// <summary>The chips on the board and a line for each part that has no temperature, with the reason when it is known.</summary>
    private ServiceState State(Temperatures values)
    {
        var lines = new List<string>(3);
        if (values.Cpu is null) lines.Add("CPU: " + (_cpu.Problem ?? "no temperature."));
        if (values.Ram is null) lines.Add("RAM: " + (_ram.Problem ?? "no sensor found."));
        if (values.Board is null) lines.Add("Board: " + (_board.Problem ?? "no sensors found."));
        return new(_board.ChipIds.ToArray(), string.Join('\n', lines));
    }

    public void Dispose()
    {
        if (_view != null) ServiceNative.UnmapViewOfFile(_view);
        if (_mapping != 0) ServiceNative.CloseHandle(_mapping);
        _cpu.Dispose();
        _ram.Dispose();
        _board.Dispose();
    }
}
