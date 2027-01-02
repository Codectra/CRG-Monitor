using System.Runtime.InteropServices;

namespace CrgMonitor;

/// <param name="Name">See Screens.NameOf. Empty for the main one, as in FloatingSpot.</param>
/// <param name="Work">The part that the taskbar leaves free.</param>
internal readonly record struct Screen(nint Monitor, string Name, Rect Area, Rect Work, uint Dpi);

internal static unsafe class Screens
{
    private const int MaxScreens = 64;
    private const uint PrimaryMonitor = 1, InterfaceName = 1, ActiveMonitor = 1;

    /// <summary>All screens that are on now. There can be none for a moment, for example while they are being changed.</summary>
    public static IReadOnlyList<Screen> All()
    {
        nint* found = stackalloc nint[MaxScreens + 1]; // the first number says how many there are
        found[0] = 0;
        Native.EnumDisplayMonitors(0, 0, &Add, found);
        var screens = new List<Screen>();
        for (int i = 1; i <= found[0]; i++)
        {
            var info = new MonitorInfoEx { Info = { Size = sizeof(MonitorInfoEx) } };
            if (!Native.GetMonitorInfoW(found[i], &info)) continue;
            if (Native.GetDpiForMonitor(found[i], 0, out uint dpi, out _) != 0) dpi = 96;
            string name = (info.Info.Flags & PrimaryMonitor) != 0 ? "" : NameOf(new(info.Device));
            screens.Add(new(found[i], name, info.Info.Monitor, info.Info.Work, dpi));
        }
        return screens;
    }

    /// <summary>
    /// What to remember a screen by. Windows numbers the screens again when one is added or the driver changes,
    /// so the number could later belong to another one. This name belongs to the monitor and its connector.
    /// </summary>
    /// <param name="device">The screen with its number.</param>
    public static string NameOf(string device)
    {
        var found = new DisplayDevice { Size = sizeof(DisplayDevice) };
        for (uint i = 0; Native.EnumDisplayDevicesW(device, i, &found, InterfaceName); i++)
            if ((found.Flags & ActiveMonitor) != 0 && found.Id[0] != 0) return new(found.Id);
        return device;
    }

    /// <summary>The screen with the name. The main one when it is not there.</summary>
    public static Screen Find(IReadOnlyList<Screen> screens, string name)
    {
        var main = screens[0];
        foreach (var screen in screens)
        {
            if (screen.Name == name) return screen;
            if (screen.Name == "") main = screen;
        }
        return main;
    }

    [UnmanagedCallersOnly]
    private static int Add(nint monitor, nint dc, Rect* area, nint* found)
    {
        if (found[0] == MaxScreens) return 0;
        found[++found[0]] = monitor;
        return 1;
    }
}
