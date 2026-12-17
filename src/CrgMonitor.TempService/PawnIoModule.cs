using System.Runtime.InteropServices;

namespace CrgMonitor.TempService;

/// <summary>One signed module loaded into the PawnIO driver, and the lock that monitoring tools share for its bus.</summary>
internal sealed unsafe class PawnIoModule(string fileName, string lockName) : IDisposable
{
    public enum Result { Ok, Busy, Unavailable }

    private const uint BusWaitMs = 200;
    private const long ReopenMs = 5000;

    private static nint s_library;

    // Everyone must be able to open the lock, otherwise tools started later (FanControl, HWiNFO) could not.
    private readonly nint _busLock = ServiceNative.WithSecurity("D:(A;;GA;;;WD)",
        security => ServiceNative.CreateMutexW(security, false, lockName));

    private nint _handle;
    private long _nextOpen;

    public string? Problem { get; private set; }

    /// <summary>False until PawnIO is installed. It can be installed any time later.</summary>
    public bool IsAvailable => _handle != 0 || Open();

    /// <summary>Holds the bus for several calls of Execute. Every success needs one Unlock on the same thread.</summary>
    public bool Lock()
    {
        if (!IsAvailable) return false;
        uint wait = ServiceNative.WaitForSingleObject(_busLock, BusWaitMs);
        if (wait is ServiceNative.WaitObject0 or ServiceNative.WaitAbandoned) return true;
        Problem = "The bus is being used by another program.";
        return false;
    }

    public void Unlock() => ServiceNative.ReleaseMutex(_busLock);

    /// <summary>Runs a function of the module while holding the bus lock.</summary>
    /// <param name="function">Name of the function, ending with a zero byte.</param>
    public Result Execute(ReadOnlySpan<byte> function, ReadOnlySpan<ulong> input, Span<ulong> output)
    {
        if (!Lock()) return _handle == 0 ? Result.Unavailable : Result.Busy;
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
        return ok ? Result.Ok : Result.Unavailable;
    }

    /// <summary>Closes the module. The next use opens it again, at most once in a few seconds.</summary>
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
        if (_busLock == 0)
        {
            Problem = "The bus lock could not be created.";
            return false;
        }
        string libraryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PawnIO", "PawnIOLib.dll");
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
        byte[] module = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, fileName));
        fixed (byte* blob = module)
            result = ((delegate* unmanaged<nint, byte*, nuint, int>)NativeLibrary.GetExport(s_library, "pawnio_load"))(_handle, blob, (nuint)module.Length);
        if (result >= 0) return true;
        Problem = $"Module {fileName} cannot be used on this computer, code 0x{result:X8}.";
        Close();
        return false;
    }
}
