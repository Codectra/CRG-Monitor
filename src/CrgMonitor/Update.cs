using System.Security.Cryptography;
using System.Text;
using CrgMonitor.Core;

namespace CrgMonitor;

/// <summary>
/// Looks for a newer version and starts its installer. This runs in a short process of its own, started by <see cref="Updater"/>,
/// so the strip itself never loads anything for the internet.
/// </summary>
/// <param name="releases">The address of the releases, with a slash at the end.</param>
/// <param name="run">Runs the installer with arguments and waits for its end. False when it cannot be started.</param>
/// <param name="openPage">Opens a web page. A portable copy has it instead of the installer, which would put an installed copy next to it.</param>
internal sealed class Update(Uri releases, string publicKey, Version current, Func<string, string, bool> run, Func<string, bool>? openPage = null)
{
    private const string SetupName = "CrgMonitorSetup.exe";
    private const int MaxSetupLength = 64 * 1024 * 1024, NotFound = 404, FileSeconds = 60, SetupSeconds = 15 * 60;

    private static readonly string InfoPath = Path.Combine(AppData.Folder, UpdateInfo.FileName);
    private static readonly string SetupFolder = Path.Combine(AppData.Folder, "update");

    public static readonly Version CurrentVersion = typeof(Update).Assembly.GetName().Version!;

    public static readonly string CurrentVersionText = CurrentVersion.ToString(3);

    public Update() : this(new("https://github.com/Codectra/CRG-Monitor/releases/"), UpdateKey.Public, CurrentVersion, RunSetup, AppData.IsPortable ? Native.OpenInBrowser : null) { }

    /// <summary>The newer version found by the last check, if there is one.</summary>
    public UpdateInfo? Available
    {
        get
        {
            try
            {
                var file = new FileInfo(InfoPath);
                if (!file.Exists || file.Length > UpdateInfo.MaxLength) return null;
                return UpdateInfo.Read(File.ReadAllText(InfoPath), publicKey) is { } info && info.Version > new Version(current.ToString(3)) ? info : null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        }
    }

    /// <summary>Downloads what the latest release says about itself. False when the server could not be asked, which is usual without internet.</summary>
    public bool Find()
    {
        try
        {
            if (Directory.Exists(SetupFolder)) Directory.Delete(SetupFolder, recursive: true); // left by the last update
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Next time. */ }
        try
        {
            using var text = new MemoryStream();
            int status = Http.Get(new(releases, "latest/download/" + UpdateInfo.FileName), text, UpdateInfo.MaxLength, FileSeconds);
            if (status is not (200 or NotFound)) return false;
            Directory.CreateDirectory(AppData.Folder);
            // A withdrawn release must not be offered any longer.
            if (status == NotFound) File.Delete(InfoPath); else File.WriteAllBytes(InfoPath, text.ToArray());
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Downloads the installer of the newest version, checks it and runs it. Throws when anything is wrong.
    /// It returns only when the user has refused the administrator rights, otherwise the installer ends this process with the strip.
    /// A portable copy only opens the page with the new version.
    /// </summary>
    public void Install(Language language)
    {
        if (openPage is not null)
        {
            if (!openPage(new Uri(releases, "latest").AbsoluteUri)) throw new IOException("The page with the new version cannot be opened.");
            return;
        }
        if (!Find()) throw new IOException("The server with updates cannot be reached.");
        if (Available is not { } update) throw new IOException("There is no newer version.");
        Directory.CreateDirectory(SetupFolder);
        string setup = Path.Combine(SetupFolder, SetupName);
        using (var file = File.Create(setup))
        {
            int status = Http.Get(new(releases, $"download/v{update.Version.ToString(3)}/{SetupName}"), file, MaxSetupLength, SetupSeconds);
            if (status != 200) throw new IOException($"The installer cannot be downloaded, the server answered {status}.");
        }
        // While it is open like this, nobody can change the file after the check.
        using var locked = new FileStream(setup, FileMode.Open, FileAccess.Read, FileShare.Read);
        string checksum = Convert.ToHexStringLower(SHA256.HashData(locked));
        if (checksum != update.Sha256) throw new IOException($"The installer is damaged, its checksum is {checksum}.");
        if (!run(setup, SetupArguments(language))) throw new IOException("The installer cannot be started.");
    }

    /// <summary>Shows only the progress, and errors. The settings stay, and a driver that the user did not want is not installed.</summary>
    internal static string SetupArguments(Language language) =>
        "/SILENT /NORESTART /UPDATE=yes /MERGETASKS=!pawnio /LANG=" + AppSettings.Name(language == Language.Chinese ? Language.English : language); // Setup has no Chinese

    private static bool RunSetup(string path, string arguments)
    {
        Native.AllowSetForegroundWindow(Native.ASFW_ANY); // so that the question about the rights does not hide behind other windows
        nint process = Native.StartProcess(path, arguments);
        if (process == 0) return false;
        Native.WaitForSingleObject(process, Native.INFINITE);
        Native.CloseHandle(process);
        return true;
    }
}
