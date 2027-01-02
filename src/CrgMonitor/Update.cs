using System.Security.Cryptography;
using System.Text;
using CrgMonitor.Core;

namespace CrgMonitor;

/// <summary>
/// Looks for a newer version and starts its installer, or lets a portable copy replace itself. This runs in a short process of its own, started by <see cref="Updater"/>,
/// so the strip itself never loads anything for the internet.
/// </summary>
/// <param name="releases">The address of the releases, with a slash at the end.</param>
/// <param name="run">Runs the installer with arguments and waits for its end, or replaces the files of a portable copy. False when it does not work.</param>
/// <param name="portable">A portable copy downloads its own .zip. The installer would put an installed copy next to it.</param>
internal sealed class Update(Uri releases, string publicKey, Version current, Func<string, string, bool> run, bool portable = false)
{
    private const string SetupName = "CrgMonitorSetup.exe", PortableName = "CrgMonitorPortable.zip";
    private const int MaxSetupLength = 64 * 1024 * 1024, NotFound = 404, FileSeconds = 60, SetupSeconds = 15 * 60;

    private static readonly string InfoPath = Path.Combine(AppData.Folder, UpdateInfo.FileName);
    private static readonly string SetupFolder = Path.Combine(AppData.Folder, "update");

    public static readonly Version CurrentVersion = typeof(Update).Assembly.GetName().Version!;

    public static readonly string CurrentVersionText = CurrentVersion.ToString(3);

    public Update() : this(new("https://github.com/Codectra/CRG-Monitor/releases/"), UpdateKey.Public, CurrentVersion,
        AppData.IsPortable ? PortableUpdate.Run : RunSetup, AppData.IsPortable) { }

    /// <summary>The newer version found by the last check, if there is one.</summary>
    public UpdateInfo? Available => Latest is { } info && info.Version > new Version(current.ToString(3)) && ChecksumIn(info) is not null ? info : null;

    /// <summary>The release that the last check found, also an old one. Null when it is not known, or not signed by the author.</summary>
    private UpdateInfo? Latest
    {
        get
        {
            try
            {
                var file = new FileInfo(InfoPath);
                return file.Exists && file.Length <= UpdateInfo.MaxLength ? UpdateInfo.Read(File.ReadAllText(InfoPath), publicKey) : null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        }
    }

    /// <summary>Downloads what the latest release says about itself. False when the server could not be asked, which is usual without internet.</summary>
    public bool Find()
    {
        DeleteDownloads(); // left by the last update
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

    /// <summary>Looks for a newer version because the user asked for it. So unlike the daily check it always says how it went.</summary>
    /// <param name="install">Runs only after the user has agreed.</param>
    /// <returns>The code with which the process ends, zero when everything is fine.</returns>
    public int Check(MenuTexts texts, Action<string> tell, Action<string> warn, Func<string, bool> ask, Func<int> install)
    {
        if (!Find() || Latest is null)
        {
            warn(texts.CheckFailed);
            return 1;
        }
        if (Available is { } update) return ask(string.Format(texts.UpdateFound, update.Version.ToString(3))) ? install() : 0;
        tell(texts.UpToDate);
        return 0;
    }

    /// <summary>
    /// Downloads the installer of the newest version, checks it and runs it. Throws when anything is wrong.
    /// It returns only when the user has refused the administrator rights, otherwise the installer ends this process with the strip.
    /// In a portable copy it returns when the new strip has started.
    /// </summary>
    public void Install(Language language)
    {
        if (!Find()) throw new IOException("The server with updates cannot be reached.");
        if (Available is not { } update) throw new IOException("There is no newer version.");
        string name = portable ? PortableName : SetupName;
        DownloadAndRun(new(releases, $"download/v{update.Version.ToString(3)}/{name}"), name, ChecksumIn(update)!, setup => run(setup, portable ? "" : SetupArguments(language)));
    }

    /// <summary>Runs only a file with the right checksum. Throws when anything is wrong.</summary>
    /// <param name="run">Gets the path of the file. False when it does not work.</param>
    internal static void DownloadAndRun(Uri address, string name, string expected, Func<string, bool> run)
    {
        Directory.CreateDirectory(SetupFolder);
        string path = Path.Combine(SetupFolder, name);
        using (var file = File.Create(path))
        {
            int status = Http.Get(address, file, MaxSetupLength, SetupSeconds);
            if (status != 200) throw new IOException($"{name} cannot be downloaded, the server answered {status}.");
        }
        // While it is open like this, nobody can change the file after the check.
        using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        string checksum = Convert.ToHexStringLower(SHA256.HashData(locked));
        if (checksum != expected) throw new IOException($"{name} is damaged, its checksum is {checksum}.");
        if (!run(path)) throw new IOException($"{name} cannot be started.");
    }

    internal static void DeleteDownloads()
    {
        try
        {
            if (Directory.Exists(SetupFolder)) Directory.Delete(SetupFolder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Next time. */ }
    }

    private string? ChecksumIn(UpdateInfo info) => portable ? info.PortableSha256 : info.Sha256;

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
