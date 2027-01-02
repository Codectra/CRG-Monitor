using System.Runtime.InteropServices;

namespace CrgMonitor;

/// <summary>Calls objects of Windows directly, the COM support of .NET would enlarge the program.</summary>
internal static unsafe partial class Com
{
    public const uint MultiThreaded = 0, ApartmentThreaded = 0x2, DisableOle1Dde = 0x4, InProcess = 1;
    /// <summary>Places of the methods that every interface has.</summary>
    public const int QueryInterface = 0, ReleaseMethod = 2;

    public static void* Method(nint instance, int place) => (*(void***)instance)[place];

    /// <summary>Lets an object go. Zero is allowed.</summary>
    public static void Release(nint instance)
    {
        if (instance != 0) ((delegate* unmanaged<nint, uint>)Method(instance, ReleaseMethod))(instance);
    }

    [LibraryImport("ole32")]
    public static partial int CoInitializeEx(nint reserved, uint flags);
    [LibraryImport("ole32")]
    public static partial void CoUninitialize();
    [LibraryImport("ole32")]
    public static partial int CoCreateInstance(in Guid kind, nint outer, uint context, in Guid wanted, out nint instance);
}
