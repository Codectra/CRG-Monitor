using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CrgMonitor;
using Microsoft.Win32;

// Windows, the settings file and the error log belong to the whole process.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

/// <summary>Keeps the tests away from the settings, the autostart and the strip of the person who runs them.</summary>
internal static class TestSetup
{
    /// <summary>Each process has its own, so that parts of the tests can run at the same time.</summary>
    public static readonly string AutostartKey = @"Software\CrgMonitorTests" + Environment.ProcessId;

    public static readonly string Folder = Path.Combine(Path.GetTempPath(), "CrgMonitorTests-" + Guid.NewGuid().ToString("N"));

    public static string ErrorLog => Path.Combine(Folder, "error.log");

    public static string Settings => Path.Combine(Folder, "settings.ini");

    [ModuleInitializer]
    internal static void Prepare()
    {
        Environment.SetEnvironmentVariable("CRG_DATA_DIR", Folder);
        Autostart.RunKey = AutostartKey;
        Autostart.ApprovedKey = AutostartKey + @"\Approved";
        Autostart.ApprovedFolderKey = AutostartKey + @"\ApprovedFolder";
        Autostart.StartupFolder = Path.Combine(Folder, "Startup");
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
            Registry.CurrentUser.DeleteSubKeyTree(AutostartKey, throwOnMissingSubKey: false);
        };
    }
}

internal static class Repository
{
    /// <summary>Tests that compare the program with other files of the project find them here.</summary>
    public static readonly string Folder = Find(AppContext.BaseDirectory);

    private static string Find(string folder) => File.Exists(Path.Combine(folder, "build.ps1")) ? folder : Find(Path.GetDirectoryName(folder.TrimEnd('\\'))!);
}

/// <summary>A test that shows something on the screen, so it runs only on the build server.</summary>
internal sealed class ServerFactAttribute : FactAttribute
{
    public static readonly string? Reason = Environment.GetEnvironmentVariable("CI") == "true" ? null : "Shows a window, so it runs only on the build server.";

    public ServerFactAttribute() => Skip = Reason;
}

/// <summary>The same with data.</summary>
internal sealed class ServerTheoryAttribute : TheoryAttribute
{
    public ServerTheoryAttribute() => Skip = ServerFactAttribute.Reason;
}

/// <summary>Counts what the process has borrowed from Windows.</summary>
internal static partial class Resources
{
    public static (int Gdi, int User) Count() => (GetGuiResources(-1, 0), GetGuiResources(-1, 1));

    [LibraryImport("user32")]
    private static partial int GetGuiResources(nint process, uint kind);
}
