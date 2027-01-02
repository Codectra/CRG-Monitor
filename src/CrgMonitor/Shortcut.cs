using System.Runtime.InteropServices;

namespace CrgMonitor;

/// <summary>Creates and reads shortcuts (.lnk). It calls the shell of Windows directly, the COM support of .NET would enlarge the program.</summary>
internal static unsafe partial class Shortcut
{
    private const int MaxPath = 1024;
    private const uint InProcess = 1, ApartmentThreaded = 0x2, DisableOle1Dde = 0x4, AsStored = 4;
    // Places of the methods in the interfaces.
    private const int QueryInterface = 0, Release = 2, GetPath = 3, SetPath = 20, Load = 5, Save = 6;

    private static readonly Guid ShellLink = new("00021401-0000-0000-C000-000000000046"), LinkInterface = new("000214F9-0000-0000-C000-000000000046"),
        FileInterface = new("0000010B-0000-0000-C000-000000000046");

    private delegate int Use(nint link, nint file);

    /// <summary>Replaces a shortcut that is already there.</summary>
    public static void Create(string path, string target)
    {
        int result = WithLink((link, file) =>
        {
            fixed (char* to = target, name = path)
            {
                int set = ((delegate* unmanaged<nint, char*, int>)Method(link, SetPath))(link, to);
                return set < 0 ? set : ((delegate* unmanaged<nint, char*, int, int>)Method(file, Save))(file, name, 1);
            }
        });
        if (result < 0) throw new IOException($"The shortcut {path} cannot be saved, error 0x{result:X8}.");
    }

    /// <summary>Where the shortcut leads, also when nothing is there any more. Null when there is no readable shortcut.</summary>
    public static string? ReadTarget(string path)
    {
        string? target = null;
        WithLink((link, file) =>
        {
            char* to = stackalloc char[MaxPath];
            fixed (char* name = path)
            {
                int result = ((delegate* unmanaged<nint, char*, uint, int>)Method(file, Load))(file, name, 0);
                if (result >= 0) result = ((delegate* unmanaged<nint, char*, int, void*, uint, int>)Method(link, GetPath))(link, to, MaxPath, null, AsStored);
                if (result >= 0 && *to != 0) target = new(to);
                return result;
            }
        });
        return target;
    }

    private static int WithLink(Use use)
    {
        nint link = 0, file = 0;
        int com = CoInitializeEx(0, ApartmentThreaded | DisableOle1Dde);
        try
        {
            int result = CoCreateInstance(ShellLink, 0, InProcess, LinkInterface, out link);
            if (result < 0) return result;
            fixed (Guid* id = &FileInterface) result = ((delegate* unmanaged<nint, Guid*, nint*, int>)Method(link, QueryInterface))(link, id, &file);
            return result < 0 ? result : use(link, file);
        }
        finally
        {
            foreach (nint used in (ReadOnlySpan<nint>)[file, link])
                if (used != 0) ((delegate* unmanaged<nint, uint>)Method(used, Release))(used);
            if (com >= 0) CoUninitialize();
        }
    }

    private static void* Method(nint instance, int place) => (*(void***)instance)[place];

    [LibraryImport("ole32")]
    private static partial int CoInitializeEx(nint reserved, uint flags);
    [LibraryImport("ole32")]
    private static partial void CoUninitialize();
    [LibraryImport("ole32")]
    private static partial int CoCreateInstance(in Guid kind, nint outer, uint context, in Guid wanted, out nint instance);
}
