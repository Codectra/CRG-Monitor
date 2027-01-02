using System.Text;
using CrgMonitor.Core;
using Microsoft.Win32;

namespace CrgMonitor;

/// <summary>
/// Where settings and the error log live. CRG_DATA_DIR overrides the folder for testing.
/// The copy from the .zip is the same program under another name, which tells it to keep everything next to itself.
/// The name cannot get lost, unlike a file next to the program when somebody unpacks only the program.
/// </summary>
internal static class AppData
{
    public static readonly string Folder = FolderOf(Environment.ProcessPath, Environment.GetEnvironmentVariable("CRG_DATA_DIR"));

    /// <summary>Only tests change it.</summary>
    public static bool IsPortable { get; internal set; } = IsPortableName(Environment.ProcessPath);

    internal static bool IsPortableName(string? program) =>
        Path.GetFileNameWithoutExtension(program)?.Contains("Portable", StringComparison.OrdinalIgnoreCase) == true;

    internal static string FolderOf(string? program, string? custom) =>
        custom is { Length: > 0 } ? custom
        : IsPortableName(program) ? Path.Combine(Path.GetDirectoryName(program)!, "data")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrgMonitor");

    /// <summary>False for example on a read-only drive. Only a real file tells, the rights alone do not.</summary>
    public static bool CanWrite(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            using var file = new FileStream(Path.Combine(folder, "write.tmp"), FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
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

/// <summary>
/// Starting with Windows. An installed copy has a value in the registry. A portable one has a shortcut in the Startup folder,
/// which everybody can see and delete, and which never changes the start of an installed copy.
/// </summary>
internal static class Autostart
{
    private const string ValueName = "CrgMonitor", ShortcutName = "CRG Monitor Portable.lnk";

    /// <summary>Tests use other places, so that they never change what starts with Windows.</summary>
    internal static string RunKey { get; set; } = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal static string StartupFolder { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.Startup);

    /// <summary>Where the Task Manager remembers the programs that the user switched off. The first byte of such a value is odd.</summary>
    internal static string ApprovedKey { get; set; } = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    internal static string ApprovedFolderKey { get; set; } = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";

    private static string ShortcutPath => Path.Combine(StartupFolder, ShortcutName);

    public static bool Enabled
    {
        get
        {
            // A shortcut can lead to where the program was before its folder was moved.
            if (AppData.IsPortable) return string.Equals(Shortcut.ReadTarget(ShortcutPath), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) && !IsSwitchedOff(ApprovedFolderKey, ShortcutName);
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string && !IsSwitchedOff(ApprovedKey, ValueName);
        }
        set
        {
            if (AppData.IsPortable)
            {
                if (value) Shortcut.Create(ShortcutPath, Environment.ProcessPath!);
                else File.Delete(ShortcutPath);
                Forget(ApprovedFolderKey, ShortcutName);
                return;
            }
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(ValueName, $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
            Forget(ApprovedKey, ValueName);
        }
    }

    private static bool IsSwitchedOff(string approvedKey, string name)
    {
        using var approved = Registry.CurrentUser.OpenSubKey(approvedKey);
        return approved?.GetValue(name) is byte[] { Length: > 0 } state && (state[0] & 1) != 0;
    }

    private static void Forget(string approvedKey, string name)
    {
        using var approved = Registry.CurrentUser.OpenSubKey(approvedKey, writable: true);
        approved?.DeleteValue(name, throwOnMissingValue: false);
    }
}
