using CrgMonitor.Core;
using Microsoft.Win32;

namespace CrgMonitor;

/// <summary>Gathers what the report about the computer says. Needs no admin rights. A part that cannot be read stays empty.</summary>
internal static unsafe class PcFactsReader
{
    private const uint Smbios = 0x52534D42; // "RSMB"

    /// <param name="snapshot">What the strip measures now.</param>
    /// <param name="section">The shared memory of the temperature service.</param>
    public static PcFacts Read(Snapshot snapshot, string section = TemperatureFrame.SectionName)
    {
        var (publishes, state) = Try(() => ServiceInfo.Read(section), (false, null));
        return new(
            Update.CurrentVersionText,
            Try(Windows, "Windows"),
            Try(Machine, MachineInfo.Unknown),
            Try(() => Value(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString")?.Trim(), null),
            Try(() => MeasuredFirst(GpuProbe.Names(), snapshot.Gpu), []),
            snapshot.Sensors,
            Try(HasService, false),
            publishes,
            state,
            Try(() => Value(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO", "DisplayVersion"), null));
    }

    /// <summary>True when the temperature service is installed.</summary>
    public static bool HasService() => Value(@"SYSTEM\CurrentControlSet\Services\CrgMonitorTemp", "ImagePath") is not null;

    /// <summary>The report puts the temperature at the first graphics, so the one the strip measures goes first.</summary>
    internal static string[] MeasuredFirst(string[] names, string? measured) =>
        Array.IndexOf(names, measured) is > 0 and var index ? [names[index], .. names[..index], .. names[(index + 1)..]] : names;

    /// <summary>For example "Windows 11 Pro 26H2 (26300.1000)". Windows 11 still calls itself Windows 10 in the registry.</summary>
    private static string Windows()
    {
        const string key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        string product = Value(key, "ProductName") ?? "Windows";
        string build = Value(key, "CurrentBuild") ?? "";
        if (int.TryParse(build, out int number) && number >= 22000) product = product.Replace("Windows 10", "Windows 11");
        string version = Value(key, "DisplayVersion") is { Length: > 0 } display ? " " + display : "";
        string update = Value(key, "UBR") is { } ubr ? "." + ubr : "";
        return product + version + (build.Length > 0 ? $" ({build}{update})" : "");
    }

    private static MachineInfo Machine()
    {
        uint size = Native.GetSystemFirmwareTable(Smbios, 0, null, 0);
        if (size == 0) return MachineInfo.Unknown;
        var table = new byte[size];
        fixed (byte* buffer = table) size = Native.GetSystemFirmwareTable(Smbios, 0, buffer, size);
        return size is 0 || size > table.Length ? MachineInfo.Unknown : Core.Smbios.Parse(table.AsSpan(0, (int)size));
    }

    /// <summary>A value in the 64-bit view of HKEY_LOCAL_MACHINE, null when it is not there.</summary>
    private static string? Value(string path, string name)
    {
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = hive.OpenSubKey(path);
        return key?.GetValue(name)?.ToString();
    }

    private static T Try<T>(Func<T> read, T fallback)
    {
        try { return read(); }
        catch (Exception) { return fallback; }
    }
}
