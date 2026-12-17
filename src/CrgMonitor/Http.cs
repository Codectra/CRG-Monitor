using System.ComponentModel;
using System.Runtime.InteropServices;

namespace CrgMonitor;

/// <summary>Downloads a file with WinHTTP, a part of Windows. The HTTP client of .NET would double the size of the program.</summary>
internal static unsafe partial class Http
{
    private const uint AutomaticProxy = 4, Secure = 0x800000, StatusCodeAsNumber = 19 | 0x20000000;
    private const int StepTimeoutMs = 20_000, BufferSize = 64 * 1024;

    /// <returns>The status of the answer, 200 when the whole file is in the target. Throws when the server cannot be reached.</returns>
    /// <param name="maxSeconds">For everything together, so that a server sending one byte a minute cannot keep the program busy.</param>
    public static int Get(Uri address, Stream target, long maxLength, int maxSeconds)
    {
        long end = Environment.TickCount64 + maxSeconds * 1000L;
        nint session = 0, connection = 0, request = 0;
        try
        {
            bool secure = address.Scheme == Uri.UriSchemeHttps;
            // Windows itself refuses to be redirected from https to http.
            session = Check(WinHttpOpen("CrgMonitor", AutomaticProxy, null, null, 0));
            Check(WinHttpSetTimeouts(session, StepTimeoutMs, StepTimeoutMs, StepTimeoutMs, StepTimeoutMs));
            connection = Check(WinHttpConnect(session, address.Host, (ushort)address.Port, 0));
            request = Check(WinHttpOpenRequest(connection, "GET", address.PathAndQuery, null, null, 0, secure ? Secure : 0));
            Check(WinHttpSendRequest(request, null, 0, 0, 0, 0, 0));
            Check(WinHttpReceiveResponse(request, 0));
            int status, size = sizeof(int);
            Check(WinHttpQueryHeaders(request, StatusCodeAsNumber, null, &status, ref size, 0));
            if (status != 200) return status;

            byte[] buffer = new byte[BufferSize];
            for (long total = 0; ;)
            {
                // Reading alone would wait for a full buffer, from a slow server for hours.
                Check(WinHttpQueryDataAvailable(request, out int available));
                if (available == 0) return status;
                int read;
                fixed (byte* start = buffer) Check(WinHttpReadData(request, start, Math.Min(available, buffer.Length), out read));
                if (read == 0) return status;
                total += read;
                if (total > maxLength) throw new IOException($"The file is longer than {maxLength} bytes.");
                if (Environment.TickCount64 > end) throw new IOException($"The download took longer than {maxSeconds} s.");
                target.Write(buffer, 0, read);
            }
        }
        finally
        {
            foreach (nint handle in (ReadOnlySpan<nint>)[request, connection, session])
                if (handle != 0) WinHttpCloseHandle(handle);
        }
    }

    private static nint Check(nint handle) => handle != 0 ? handle : throw Error();

    private static void Check(bool succeeded)
    {
        if (!succeeded) throw Error();
    }

    private static IOException Error()
    {
        int code = Marshal.GetLastPInvokeError();
        return new($"The download failed, error {code}.", new Win32Exception(code));
    }

    [LibraryImport("winhttp", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint WinHttpOpen(string agent, uint access, string? proxy, string? bypass, uint flags);
    [LibraryImport("winhttp", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WinHttpSetTimeouts(nint session, int resolve, int connect, int send, int receive);
    [LibraryImport("winhttp", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint WinHttpConnect(nint session, string host, ushort port, uint reserved);
    [LibraryImport("winhttp", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint WinHttpOpenRequest(nint connection, string verb, string path, string? version, string? referrer, nint types, uint flags);
    [LibraryImport("winhttp", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WinHttpSendRequest(nint request, string? headers, uint headersLength, nint body, uint bodyLength, uint totalLength, nint context);
    [LibraryImport("winhttp", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WinHttpReceiveResponse(nint request, nint reserved);
    [LibraryImport("winhttp", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WinHttpQueryHeaders(nint request, uint level, string? name, int* value, ref int length, nint index);
    [LibraryImport("winhttp", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WinHttpQueryDataAvailable(nint request, out int available);
    [LibraryImport("winhttp", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WinHttpReadData(nint request, byte* buffer, int length, out int read);
    [LibraryImport("winhttp")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WinHttpCloseHandle(nint handle);
}
