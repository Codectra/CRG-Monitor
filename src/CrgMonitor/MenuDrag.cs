using System.Runtime.InteropServices;

namespace CrgMonitor;

/// <summary>
/// Lets the user drag the first items of an open menu by the dots at their left edge. Menus cannot do that
/// on their own, so this sees the mouse messages before the menu does.
/// </summary>
internal sealed unsafe class MenuDrag : IDisposable
{
    private const int LeftButton = 1; // in wParam of mouse messages
    private static MenuDrag? s_current;

    private readonly nint _menu, _hook, _hand = Native.LoadCursorW(0, Native.IDC_HAND), _arrow = Native.LoadCursorW(0, Native.IDC_ARROW);
    private readonly int _count, _gripWidth;
    private readonly Action<int, int> _moved;
    private int _dragged = -1;
    private bool _handShown;

    /// <param name="count">How many items from the top can be dragged.</param>
    /// <param name="gripWidth">How far from the left edge of a row the dots reach.</param>
    /// <param name="moved">Called with the old and the new place of an item. It has to rewrite the rows between them.</param>
    public MenuDrag(nint menu, int count, int gripWidth, Action<int, int> moved)
    {
        (_menu, _count, _gripWidth, _moved, s_current) = (menu, count, gripWidth, moved, this);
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
            if (code == Native.MSGF_MENU && s_current is { } drag && drag.Handle(*(Msg*)lParam)) return 1;
        }
        catch (Exception e) { ErrorLog.Write(e); }
        return Native.CallNextHookEx(0, code, wParam, lParam);
    }

    /// <summary>True when the menu must not see the message.</summary>
    private bool Handle(in Msg message)
    {
        // While a menu is open, the mouse position is in screen coordinates.
        var point = new Point((short)message.LParam, (short)(message.LParam >> 16));
        switch (message.Message)
        {
            case Native.WM_LBUTTONDOWN:
                _dragged = IsGrip(point) ? ItemAt(point) : -1;
                return _dragged >= 0;

            case Native.WM_LBUTTONUP when _dragged >= 0:
                _dragged = -1;
                ShowHand(IsGrip(point));
                return true;

            case Native.WM_MOUSEMOVE:
                if ((message.WParam & LeftButton) == 0) _dragged = -1; // also when the button was released elsewhere
                ShowHand(_dragged >= 0 || IsGrip(point));
                return _dragged >= 0 && !DragTo(ItemAt(point));
        }
        return false;
    }

    /// <summary>False outside of the items. Otherwise the dragged one gets under the mouse and the menu can highlight it.</summary>
    private bool DragTo(int target)
    {
        if (target < 0) return false;
        if (target != _dragged)
        {
            int from = _dragged;
            _dragged = target;
            _moved(from, target);
        }
        return true;
    }

    private void ShowHand(bool show)
    {
        if (show != _handShown) Native.SetCursor(show ? _hand : _arrow);
        _handShown = show;
    }

    private bool IsGrip(Point point) =>
        ItemAt(point) is >= 0 and var item && Native.GetMenuItemRect(0, _menu, item, out var row) && point.X < row.Left + _gripWidth;

    private int ItemAt(Point point)
    {
        int item = Native.MenuItemFromPoint(0, _menu, point);
        return item < _count ? item : -1;
    }
}
