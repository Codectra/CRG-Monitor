namespace CrgMonitor;

/// <summary>
/// Decides when to look for a newer version. The strip calls it from its timer, so it must never wait for anything.
/// The time comes from <see cref="Native.GetTickCount64"/>, otherwise a notebook used for an hour a day would look once in 24 days.
/// </summary>
internal sealed class Updater(Func<string, nint> start, Func<Version?> readAvailable, long now)
{
    public const string FindArgument = "--find-update", CheckArgument = "--check-update", InstallArgument = "--update";
    private const long FirstDelayMs = 60_000, RetryMs = 3_600_000, IntervalMs = 24 * RetryMs;

    private nint _process;
    private long _nextCheck = now + FirstDelayMs;
    private bool _enabled;

    /// <summary>Starts this program again for a moment, only to do the job given by the argument.</summary>
    public Updater() : this(argument => Native.StartProcess(Environment.ProcessPath!, argument), () => new Update().Available?.Version, Native.GetTickCount64()) { }

    public Version? Available { get; private set; }

    /// <summary>A check or an update is running. An update runs until the installer ends or closes the strip.</summary>
    public bool IsBusy => _process != 0;

    /// <summary>True when <see cref="Available"/> has changed.</summary>
    public bool Tick(long now, bool enabled)
    {
        var before = Available;
        if (_process != 0 && Native.HasExited(_process, out uint code))
        {
            Native.CloseHandle(_process);
            _process = 0;
            _nextCheck = now + (code == 0 ? IntervalMs : RetryMs);
            Available = readAvailable();
        }
        if (enabled && !_enabled) Available = readAvailable(); // from the last time
        if (!enabled)
        {
            Available = null;
            if (_enabled) _nextCheck = now; // Right after it is turned on again.
        }
        else if (_process == 0 && now >= _nextCheck) Start(FindArgument, now);
        _enabled = enabled;
        return Available != before;
    }

    /// <summary>Looks right away, because the user asked for it. The started process says how it went.</summary>
    public void Check(long now)
    {
        if (!IsBusy) Start(CheckArgument, now);
    }

    public void Install(long now)
    {
        if (!IsBusy) Start(InstallArgument, now);
    }

    private void Start(string argument, long now)
    {
        _process = start(argument);
        _nextCheck = now + RetryMs;
    }
}
