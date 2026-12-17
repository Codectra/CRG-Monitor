namespace CrgMonitor.Core;

/// <summary>Cumulative times from GetSystemTimes. Kernel time includes idle time.</summary>
public readonly record struct CpuTimes(ulong Idle, ulong Kernel, ulong User);

public static class LoadMath
{
    /// <summary>How much busier (in percentage points) another GPU must be to be shown instead of the primary one.</summary>
    private const double GpuSwitchLead = 10;

    public static double? CpuPercent(CpuTimes prev, CpuTimes now)
    {
        if (now.Idle < prev.Idle || now.Kernel < prev.Kernel || now.User < prev.User) return null;
        double total = (now.Kernel - prev.Kernel) + (double)(now.User - prev.User);
        if (total <= 0) return null;
        return Math.Clamp(100 * (total - (now.Idle - prev.Idle)) / total, 0, 100);
    }

    public static double? NodePercent(long prev, long now, double elapsed100ns)
    {
        if (now < prev || elapsed100ns <= 0) return null;
        return Math.Min(100, 100 * (now - prev) / elapsed100ns);
    }

    public static int PickGpu(ReadOnlySpan<double?> loads, int primary)
    {
        int busiest = -1;
        for (int i = 0; i < loads.Length; i++)
            if (loads[i] is double load && (busiest < 0 || load > loads[busiest]))
                busiest = i;
        if (busiest < 0) return primary;
        double? primaryLoad = primary < loads.Length ? loads[primary] : null;
        return primaryLoad is null || loads[busiest] - primaryLoad >= GpuSwitchLead ? busiest : primary;
    }

    private const int GraphFromCelsius = 20;

    /// <summary>Where a temperature is on its graph, which goes from room temperature to its limit. From zero it would look like a flat line.</summary>
    public static double? TemperaturePercent(double? celsius, int limit) =>
        celsius is double c ? Math.Clamp((c - GraphFromCelsius) * 100 / (limit - GraphFromCelsius), 0, 100) : null;
}
