using System.Runtime.InteropServices;

namespace CrgMonitor;

/// <summary>Sees the messages of an open menu before the menu does, for everything that menus cannot do on their own.</summary>
internal sealed unsafe class MenuFilter : IDisposable
{
    /// <summary>True when the menu must not see the message.</summary>
    public delegate bool Handler(in Msg message);

    private static MenuFilter? s_current;

    private readonly nint _hook;
    private readonly Handler[] _handlers;

    public MenuFilter(params Handler[] handlers)
    {
        (_handlers, s_current) = (handlers, this);
        _hook = Native.SetWindowsHookExW(Native.WH_MSGFILTER, &Filter, 0, Native.GetCurrentThreadId());
    }

    public void Dispose()
    {
        if (_hook != 0) Native.UnhookWindowsHookEx(_hook);
        s_current = null;
    }

    [UnmanagedCallersOnly]
    private static nint Filter(int code, nint wParam, nint lParam)
    {
        try
        {
            if (code == Native.MSGF_MENU && s_current is { } current)
                foreach (var handler in current._handlers)
                    if (handler(*(Msg*)lParam)) return 1;
        }
        catch (Exception e) { ErrorLog.Write(e); }
        return Native.CallNextHookEx(0, code, wParam, lParam);
    }
}
