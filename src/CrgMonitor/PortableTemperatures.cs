using CrgMonitor.Core;

namespace CrgMonitor;

/// <summary>
/// The temperatures of the CPU, RAM and motherboard in a portable copy. Reading them needs administrator rights and a driver.
/// An installed copy has a service for that. Here the program of the service, the reader, runs only as long as the strip, and Windows asks for the rights every time.
/// The strip calls this from its timer, so it must never wait for anything.
/// </summary>
internal sealed class PortableTemperatures
{
    /// <summary>Starts this program for a moment, only to ask for what is missing and to start the reader. After it comes the name of a mutex.</summary>
    public const string StartArgument = "--temperatures";
    /// <summary>The exit codes of that process.</summary>
    public const int Started = 0, Refused = 1, NoDriver = 2;

    /// <summary>Tests replace these, so that they never ask for the rights.</summary>
    internal static string Reader { get; set; } = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "temperatures", "CrgMonitorTemp.exe");
    internal static Func<string, nint> Launch { get; set; } = arguments => Native.StartProcess(Environment.ProcessPath!, arguments);
    internal static Func<bool> HasService { get; set; } = PcFactsReader.HasService;

    private bool? _on;
    private bool _chosen;
    private nint _strip, _process;

    /// <summary>The service of an installed copy is enough also for a portable one.</summary>
    public static bool IsOffered(bool on) => AppData.IsPortable && (on || File.Exists(Reader) && !HasService());

    /// <summary>False when the user refused, and the setting has to be turned off.</summary>
    public bool Tick(bool on)
    {
        if (!AppData.IsPortable) return true;
        bool refused = false;
        if (_process != 0 && Native.HasExited(_process, out uint code))
        {
            Native.CloseHandle(_process);
            _process = 0;
            // It can have been turned off since then. And Windows refuses by itself when nobody answers,
            // for example after the computer was started, so only an answer to a click is final.
            refused = _on == true && (code == NoDriver || code != Started && _chosen);
            if (code != Started) Release();
        }
        if (on && !refused && _on != true && _process == 0) refused = !Start();
        if (on && !refused) return true;
        Release();
        _on = false;
        return !refused;
    }

    private bool Start()
    {
        _chosen = _on is not null;
        _on = true;
        if (HasService()) return true;
        // Each reader has its own name, the last one may still be ending.
        string name = @"Local\CrgMonitorTemperatures-" + Guid.NewGuid().ToString("N");
        _strip = Native.CreateOwnedMutex(name);
        _process = Launch($"{StartArgument} {name}");
        return _process != 0 || !_chosen;
    }

    /// <summary>The reader then ends.</summary>
    private void Release()
    {
        if (_strip == 0) return;
        Native.ReleaseMutex(_strip);
        Native.CloseHandle(_strip);
        _strip = 0;
    }
}

/// <summary>Starts the reader, and before that offers the driver when it is missing. It waits for the user, so it runs in a short process of its own.</summary>
internal static class TemperatureStart
{
    /// <summary>The same file as in the installer.</summary>
    public const string DriverAddress = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe",
        DriverChecksum = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032";
    private const uint RestartRequired = 3010;

    /// <param name="strip">The name of the mutex.</param>
    /// <returns>The exit code for <see cref="PortableTemperatures"/>.</returns>
    public static int Run(string strip, MenuTexts texts)
    {
        bool hasDriver = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PawnIO", "PawnIOLib.dll"));
        return Run(hasDriver, () => Ask(texts.DriverNeeded), () => InstallDriver(texts), () => StartReader(strip));
    }

    internal static int Run(bool hasDriver, Func<bool> ask, Func<bool> installDriver, Func<bool> read)
    {
        if (!hasDriver)
        {
            if (!ask()) return PortableTemperatures.NoDriver;
            if (!installDriver()) return PortableTemperatures.Refused;
        }
        return read() ? PortableTemperatures.Started : PortableTemperatures.Refused;
    }

    private static bool Ask(string question) =>
        Native.MessageBoxW(0, question, "CRG Monitor", Native.MB_YESNO | Native.MB_ICONQUESTION | Native.MB_SETFOREGROUND) == Native.IDYES;

    /// <summary>False when the user refused the rights, or when it did not work. That is said at once.</summary>
    private static bool InstallDriver(MenuTexts texts)
    {
        try
        {
            bool allowed = false;
            uint code = 0;
            Update.DownloadAndRun(new(DriverAddress), "PawnIO_setup.exe", DriverChecksum, path =>
            {
                nint setup = Native.StartElevated(path, "-install -silent");
                allowed = setup != 0;
                if (!allowed) return true;
                Native.WaitForSingleObject(setup, Native.INFINITE);
                Native.HasExited(setup, out code);
                Native.CloseHandle(setup);
                return true;
            });
            Update.DeleteDownloads();
            // After a restart of Windows the driver works, the reader waits for it.
            return code is 0 or RestartRequired ? allowed : throw new IOException($"The setup of PawnIO ended with code {code}.");
        }
        catch (Exception e)
        {
            ErrorLog.Write(e);
            Native.MessageBoxW(0, texts.DriverFailed, "CRG Monitor", Native.MB_ICONWARNING | Native.MB_SETFOREGROUND);
            return false;
        }
    }

    private static bool StartReader(string strip)
    {
        try
        {
            nint reader = Native.StartElevated(PortableTemperatures.Reader, $"{TemperatureFrame.ForStripArgument} {strip}");
            return reader != 0 && Native.CloseHandle(reader);
        }
        catch (IOException e)
        {
            ErrorLog.Write(e);
            return false;
        }
    }
}
