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
    private static readonly string FilePath = Path.Combine(AppData.Folder, "settings.ini");

    public static AppSettings Load()
    {
        try { return File.Exists(FilePath) ? AppSettings.Parse(File.ReadAllText(FilePath)) : new(); }
        catch (Exception e)
        {
            ErrorLog.Write(e);
            return new();
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(AppData.Folder);
            string temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, settings.Serialize());
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception e) { ErrorLog.Write(e); }
    }
}

internal static class ErrorLog
{
    private const long MaxBytes = 64 * 1024;
    private static readonly Lock Gate = new();
    private static string? _last;

    public static void Write(Exception error)
    {
        try
        {
            lock (Gate)
            {
                // A source that keeps failing the same way must not write to the disk every second.
                string text = error.ToString();
                if (text == _last) return;
                _last = text;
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
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", ValueName = "CrgMonitor";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(ValueName, $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
