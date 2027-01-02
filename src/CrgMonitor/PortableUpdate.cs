namespace CrgMonitor;

/// <summary>Puts the files of a downloaded .zip in the place of this portable copy. An installed copy has the installer for that.</summary>
internal static class PortableUpdate
{
    /// <summary>The mutex that a strip owns as long as it runs.</summary>
    public const string InstanceName = @"Local\CrgMonitor";
    private const string ProgramName = "CrgMonitorPortable.exe";
    private const int EndMs = 10_000;

    /// <summary>Replaces the files and starts the strip again. False when the old version had to come back.</summary>
    /// <param name="arguments">Only the installer needs them.</param>
    public static bool Run(string package, string arguments)
    {
        string fresh = Path.Combine(Path.GetDirectoryName(package)!, "new");
        Unpack(package, fresh);
        return Replace(fresh, Environment.ProcessPath!, CloseStrip, Start);
    }

    /// <summary>Uses the tar.exe of Windows. What .NET has for it would make the program a quarter larger.</summary>
    internal static void Unpack(string package, string folder)
    {
        Directory.CreateDirectory(folder);
        // It does not understand every letter on its command line, so it gets the name without the folder of the user.
        nint tar = Native.StartProcess(Path.Combine(Environment.SystemDirectory, "tar.exe"), "-xf " + Path.GetRelativePath(folder, package), folder);
        if (tar == 0) throw new IOException("tar.exe cannot be started.");
        Native.WaitForSingleObject(tar, Native.INFINITE);
        Native.HasExited(tar, out uint code);
        Native.CloseHandle(tar);
        if (code != 0) throw new IOException($"{Path.GetFileName(package)} cannot be unpacked, tar.exe ended with code {code}.");
    }

    /// <param name="fresh">The folder with the new files. Everything that is not in it stays as it is.</param>
    /// <param name="program">The program that runs now. The user can have given it another name.</param>
    /// <param name="closeStrip">False when the strip does not end.</param>
    internal static bool Replace(string fresh, string program, Func<bool> closeStrip, Func<string, bool> start)
    {
        if (!File.Exists(Path.Combine(fresh, ProgramName))) throw new IOException($"The update has no {ProgramName}.");
        string folder = Path.GetDirectoryName(program)!, old = fresh + ".old";
        var moves = new Stack<(string From, string To)>();
        void Move(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Move(from, to, overwrite: true);
            moves.Push((from, to));
        }

        bool closed = false, started = false;
        try
        {
            foreach (string file in Directory.GetFiles(fresh, "*", SearchOption.AllDirectories))
            {
                string name = Path.GetRelativePath(fresh, file), target = name == ProgramName ? program : Path.Combine(folder, name);
                // A program that runs cannot be deleted, but it can be moved. The next check for updates deletes it.
                if (File.Exists(target)) Move(target, Path.Combine(old, name));
                Move(file, target);
            }
            closed = closeStrip();
            return started = closed && start(program);
        }
        finally
        {
            if (!started)
            {
                while (moves.TryPop(out var move)) File.Move(move.To, move.From, overwrite: true);
                if (closed) start(program);
            }
        }
    }

    /// <summary>Waits until no strip owns the mutex, so that a new one can start.</summary>
    internal static bool WaitForEnd(string instance, int milliseconds)
    {
        using var mutex = new Mutex(false, instance);
        try
        {
            if (!mutex.WaitOne(milliseconds)) return false;
            mutex.ReleaseMutex();
        }
        catch (AbandonedMutexException) { mutex.ReleaseMutex(); } // The strip ends without releasing it.
        return true;
    }

    private static bool CloseStrip()
    {
        nint strip = Native.FindWindowW(StripWindow.ControllerClass, null);
        if (strip != 0) Native.PostMessageW(strip, Native.WM_CLOSE, 0, 0);
        return WaitForEnd(InstanceName, EndMs);
    }

    private static bool Start(string program)
    {
        nint process = Native.StartProcess(program, "");
        return process != 0 && Native.CloseHandle(process);
    }
}
