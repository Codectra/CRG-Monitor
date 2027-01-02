using System.Runtime.InteropServices;

namespace CrgMonitor.TempService;

/// <summary>
/// Reads the temperatures without a service, for a portable strip that started this program with administrator rights.
/// It gets nothing from the strip but the name of a mutex, and ends as soon as the strip gives the mutex up or ends itself.
/// </summary>
internal static unsafe class StripReader
{
    private static volatile Publisher? s_publisher;

    /// <param name="strip">The name of the mutex.</param>
    /// <returns>The exit code of the program.</returns>
    public static int Run(string strip, Func<Publisher> open, int intervalMs)
    {
        if (!Mutex.TryOpenExisting(strip, out var mutex)) return 0;
        var ended = new ManualResetEvent(false);
        new Thread(() =>
        {
            try { mutex.WaitOne(); }
            catch (AbandonedMutexException) { /* The strip ended without releasing it. */ }
            ended.Set();
        }) { IsBackground = true }.Start();

        nint resume = 0;
        try
        {
            using var publisher = open();
            s_publisher = publisher;
            // A service is told about the end of sleep, another program has to ask for it.
            ServiceNative.PowerRegisterSuspendResumeNotification(ServiceNative.DeviceNotifyCallback, new() { Callback = &OnPower }, out resume);
            publisher.Run(ended, intervalMs);
            return 0;
        }
        catch { return 1; } // The strip then shows no temperature.
        finally
        {
            if (resume != 0) ServiceNative.PowerUnregisterSuspendResumeNotification(resume);
            s_publisher = null;
        }
    }

    [UnmanagedCallersOnly]
    private static uint OnPower(nint context, uint type, nint setting)
    {
        if (type == ServiceNative.ResumeAutomatic) s_publisher?.ReopenSensors();
        return 0;
    }
}
