using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CrgMonitor;
using Microsoft.Win32;

// Windows, the settings file and the error log belong to the whole process.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

/// <summary>Keeps the tests away from the settings, the autostart and the strip of the person who runs them.</summary>
internal static class TestSetup
{
    public const string AutostartKey = @"Software\CrgMonitorTests";

    public static readonly string Folder = Path.Combine(Path.GetTempPath(), "CrgMonitorTests-" + Guid.NewGuid().ToString("N"));

    public static string ErrorLog => Path.Combine(Folder, "error.log");

    public static string Settings => Path.Combine(Folder, "settings.ini");

    [ModuleInitializer]
    internal static void Prepare()
    {
        Environment.SetEnvironmentVariable("CRG_DATA_DIR", Folder);
        Autostart.RunKey = AutostartKey;
        Autostart.ApprovedKey = AutostartKey + @"\Approved";
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
            Registry.CurrentUser.DeleteSubKeyTree(AutostartKey, throwOnMissingSubKey: false);
        };
    }
}

/// <summary>A test that shows something on the screen, so it runs only on the build server.</summary>
internal sealed class ServerFactAttribute : FactAttribute
{
    public ServerFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("CI") != "true") Skip = "Shows a window, so it runs only on the build server.";
    }
}

/// <summary>Counts what the process has borrowed from Windows.</summary>
internal static partial class Resources
{
    public static (int Gdi, int User) Count() => (GetGuiResources(-1, 0), GetGuiResources(-1, 1));

    [LibraryImport("user32")]
    private static partial int GetGuiResources(nint process, uint kind);
}
