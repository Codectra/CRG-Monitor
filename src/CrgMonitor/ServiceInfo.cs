using CrgMonitor.Core;

namespace CrgMonitor;

/// <summary>Looks once at what the temperature service publishes, for the report about the computer.</summary>
internal static unsafe class ServiceInfo
{
    private const uint FileMapRead = 4;

    /// <summary>Publishes is false when the service does not run, or when it is older and has no temperature to publish.</summary>
    public static (bool Publishes, ServiceState? State) Read(string section = TemperatureFrame.SectionName)
    {
        nint mapping = Native.OpenFileMappingW(FileMapRead, false, section);
        if (mapping == 0) return (false, null);
        byte* view = null;
        try
        {
            // Zero maps everything there is, whole pages, so an older and shorter frame ends with zeros.
            view = Native.MapViewOfFile(mapping, FileMapRead, 0, 0, 0);
            if (view == null) return (false, null);
            var frame = new ReadOnlySpan<byte>(view, TemperatureFrame.Size);
            long now = Environment.TickCount64;
            var state = TemperatureFrame.ReadState(frame, now);
            return (state is not null || TemperatureFrame.Read(frame, now) != default, state);
        }
        finally
        {
            if (view != null) Native.UnmapViewOfFile(view);
            Native.CloseHandle(mapping);
        }
    }
}
