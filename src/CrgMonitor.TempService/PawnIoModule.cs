using System.Runtime.InteropServices;

namespace CrgMonitor.TempService;

internal enum ModuleResult { Ok, Busy, Unavailable }

/// <summary>What the sensors need from a driver. Tests replace it, so that they never touch the hardware.</summary>
internal interface IDriverModule : IDisposable
{
    /// <summary>False until the driver is installed. It can be installed any time later.</summary>
    bool IsAvailable { get; }

    /// <summary>Why the last use failed.</summary>
    string? Problem { get; }

    /// <summary>Holds the bus for several calls of Execute. Every success needs one Unlock on the same thread.</summary>
    bool Lock();

    void Unlock();

    /// <summary>Runs a function of the module while holding the bus lock.</summary>
    /// <param name="function">Name of the function, ending with a zero byte.</param>
    ModuleResult Execute(ReadOnlySpan<byte> function, ReadOnlySpan<ulong> input, Span<ulong> output);

    /// <summary>Closes the module. The next use opens it again, at most once in a few seconds.</summary>
    void Close();
}

/// <summary>One signed module loaded into the PawnIO driver, and the lock that monitoring tools share for its bus.</summary>
/// <param name="lockName">Null when the module reads something that programs do not have to share.</param>
/// <param name="folder">Where PawnIO is, below Program Files.</param>
internal sealed unsafe class PawnIoModule(string fileName, string? lockName, string folder = "PawnIO") : IDriverModule
{
    private const uint BusWaitMs = 200;
    private const long ReopenMs = 5000;

    private static nint s_library;

    // Everyone must be able to open the lock, otherwise tools started later (FanControl, HWiNFO) could not.
    private readonly nint _busLock = lockName is null ? 0 : ServiceNative.WithSecurity("D:(A;;GA;;;WD)",
        security => ServiceNative.CreateMutexW(security, false, lockName!));

    private nint _handle;
    private long _nextOpen;
    private byte[]? _module;

    public string FileName => fileName;

    public string? Problem { get; private set; }

    public bool IsAvailable => _handle != 0 || Open();

    public bool Lock()
    {
        if (!IsAvailable) return false;
        if (lockName is null) return true;
        uint wait = ServiceNative.WaitForSingleObject(_busLock, BusWaitMs);
        if (wait is ServiceNative.WaitObject0 or ServiceNative.WaitAbandoned) return true;
        Problem = "The bus is being used by another program.";
        return false;
    }

    public void Unlock()
    {
        if (_busLock != 0) ServiceNative.ReleaseMutex(_busLock);
    }

    public ModuleResult Execute(ReadOnlySpan<byte> function, ReadOnlySpan<ulong> input, Span<ulong> output)
    {
        if (!Lock()) return _handle == 0 ? ModuleResult.Unavailable : ModuleResult.Busy;
        int result;
        nuint returned = 0;
        try
        {
            var execute = (delegate* unmanaged<nint, byte*, ulong*, nuint, ulong*, nuint, nuint*, int>)NativeLibrary.GetExport(s_library, "pawnio_execute");
            fixed (byte* name = function)
            fixed (ulong* source = input)
            fixed (ulong* target = output)
                result = execute(_handle, name, source, (nuint)input.Length, target, (nuint)output.Length, &returned);
        }
        finally { Unlock(); }

        bool ok = result >= 0;
        Problem = ok ? null : $"Reading failed, code 0x{result:X8}.";
        return ok ? ModuleResult.Ok : ModuleResult.Unavailable;
    }

    public void Close()
    {
        if (_handle != 0) ((delegate* unmanaged<nint, int>)NativeLibrary.GetExport(s_library, "pawnio_close"))(_handle);
        _handle = 0;
    }

    public void Dispose() => Close();

    private bool Open()
    {
        if (Environment.TickCount64 < _nextOpen) return false;
        _nextOpen = Environment.TickCount64 + ReopenMs;
        if (_busLock == 0 && lockName is not null)
        {
            Problem = "The bus lock could not be created.";
            return false;
        }
        // An antivirus may take the file away or hold it for a moment. Then only this module is missing, the service goes on.
        try { _module ??= File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, fileName)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Problem = $"Module {fileName} cannot be read.";
            return false;
        }
        string libraryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), folder, "PawnIOLib.dll");
        if (s_library == 0 && !NativeLibrary.TryLoad(libraryPath, out s_library))
        {
            Problem = "PawnIO is not installed.";
            return false;
        }

        nint handle = 0;
        int result = ((delegate* unmanaged<nint*, int>)NativeLibrary.GetExport(s_library, "pawnio_open"))(&handle);
        if (result < 0)
        {
            Problem = $"PawnIO cannot be opened, code 0x{result:X8}. It needs administrator rights.";
            return false;
        }
        _handle = handle;
        fixed (byte* blob = _module)
            result = ((delegate* unmanaged<nint, byte*, nuint, int>)NativeLibrary.GetExport(s_library, "pawnio_load"))(_handle, blob, (nuint)_module.Length);
        if (result >= 0) return true;
        Problem = $"Module {fileName} cannot be used on this computer, code 0x{result:X8}.";
        Close();
        return false;
    }
}
