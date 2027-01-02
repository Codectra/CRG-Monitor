namespace CrgMonitor;

/// <summary>Puts a downloaded program in the place of this portable copy. An installed copy has the installer for that.</summary>
internal static class PortableUpdate
{
    /// <summary>The mutex that a strip owns as long as it runs.</summary>
    public const string InstanceName = @"Local\CrgMonitor";
    private const int EndMs = 10_000;

    /// <summary>Replaces the program and starts the strip again. False when the old version had to come back.</summary>
    /// <param name="arguments">Only the installer needs them.</param>
    public static bool Run(string downloaded, string arguments) => Replace(downloaded, Environment.ProcessPath!, CloseStrip, Start);

    /// <param name="closeStrip">False when the strip does not end.</param>
    internal static bool Replace(string downloaded, string program, Func<bool> closeStrip, Func<string, bool> start)
    {
        // A program that runs cannot be deleted, but it can be moved. The next check for updates deletes it with the whole folder.
        string old = downloaded + ".old";
        File.Move(program, old, overwrite: true);
        bool closed = false, started = false;
        try
        {
            File.Move(downloaded, program);
            closed = closeStrip();
            return started = closed && start(program);
        }
        finally
        {
            if (!started)
            {
                if (File.Exists(program)) File.Move(program, downloaded);
                File.Move(old, program);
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
