using System.Text;
using CrgMonitor.Core;
using Microsoft.Win32;

namespace CrgMonitor;

/// <summary>Where settings and the error log live. CRG_DATA_DIR overrides the folder for testing.</summary>
internal static class AppData
{
    public static readonly string Folder = Environment.GetEnvironmentVariable("CRG_DATA_DIR") is { Length: > 0 } custom
        ? custom
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrgMonitor");
}

internal static class SettingsStore
{
    private const int ReadAttempts = 20;
    private static readonly string FilePath = Path.Combine(AppData.Folder, "settings.ini");

    public static AppSettings Load() => Load(() => Thread.Sleep(100));

    internal static AppSettings Load(Action wait)
    {
        for (int attemptsLeft = ReadAttempts; ; attemptsLeft--)
        {
            try { return File.Exists(FilePath) ? AppSettings.Parse(File.ReadAllText(FilePath)) : new(); }
            // Defaults would replace the settings with the next change, so wait for whoever is using the file.
            catch (IOException) when (attemptsLeft > 0) { wait(); }
            catch (Exception e)
            {
                ErrorLog.Write(e);
                // There are settings, only unreadable now. Nothing that belongs to the first start may be saved over them.
                return new() { FirstRunDone = true, DiskOffered = true };
            }
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(AppData.Folder);
            string temporary = FilePath + ".tmp";
            using (var file = File.Create(temporary))
            {
                file.Write(Encoding.UTF8.GetBytes(settings.Serialize()));
                file.Flush(flushToDisk: true); // Otherwise a power failure could leave an empty file.
            }
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception e) { ErrorLog.Write(e); }
    }
}

internal static class ErrorLog
{
    private const long MaxBytes = 64 * 1024;
    private const int MaxErrors = 100;
    private static readonly Lock Gate = new();
    private static readonly HashSet<string> Written = [];

    public static void Write(Exception error)
    {
        try
        {
            lock (Gate)
            {
                // A source that keeps failing the same way must not write to the disk every second.
                string text = error.ToString();
                if (Written.Count == MaxErrors || !Written.Add(text)) return;
                Directory.CreateDirectory(AppData.Folder);
                string path = Path.Combine(AppData.Folder, "error.log");
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes) File.Delete(path);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}\n\n");
            }
        }
        catch { /* Logging must never take the app down. */ }
    }
}

internal static class Autostart
{
    private const string ValueName = "CrgMonitor";

    /// <summary>Tests use another key, so that they never change what starts with Windows.</summary>
    internal static string RunKey { get; set; } = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Where the Task Manager remembers the programs that the user switched off. The first byte of such a value is odd.</summary>
    internal static string ApprovedKey { get; set; } = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static bool Enabled
    {
        get
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey), approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            bool switchedOff = approved?.GetValue(ValueName) is byte[] { Length: > 0 } state && (state[0] & 1) != 0;
            return key?.GetValue(ValueName) is string && !switchedOff;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(ValueName, $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            approved?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
