using CrgMonitor.Core;

namespace CrgMonitor;

/// <summary>Choosing a look leaves the menu open, so that the user can go on with a graph or colors. A click elsewhere closes it, as always.</summary>
/// <param name="choose">Gets the command of the chosen item.</param>
internal sealed class MenuChoices(nint menu, Action<int> choose)
{
    private bool _pressed;

    /// <summary>True when the menu must not see the message. A menu that saw only one half of a click would wait for the other one.</summary>
    public bool Handle(in Msg message)
    {
        switch (message.Message)
        {
            case Native.WM_LBUTTONDOWN or Native.WM_LBUTTONDBLCLK or Native.WM_RBUTTONDOWN or Native.WM_RBUTTONDBLCLK:
                _pressed = At(message) != 0;
                return _pressed;

            case Native.WM_LBUTTONUP or Native.WM_RBUTTONUP when _pressed:
                _pressed = false;
                Choose(At(message)); // nothing when the mouse has left it meanwhile
                return true;

            case Native.WM_KEYDOWN when message.WParam == Native.VK_RETURN:
                return Choose(Highlighted());
        }
        return false;
    }

    private bool Choose(int command)
    {
        if (command != 0) choose(command);
        return command != 0;
    }

    /// <summary>The command under the mouse, zero when there is no look.</summary>
    private static int At(in Msg message)
    {
        // While a menu is open, the mouse position is in screen coordinates.
        var point = new Point((short)message.LParam, (short)(message.LParam >> 16));
        nint shown = MenuFilter.MenuAt(point);
        return HasLooks(shown) && Native.MenuItemFromPoint(0, shown, point) is >= 0 and var item ? Native.GetMenuItemID(shown, item) : 0;
    }

    private int Highlighted()
    {
        foreach (nint submenu in Looks(menu))
            for (int item = 0; item < Native.GetMenuItemCount(submenu); item++)
                if ((Native.GetMenuState(submenu, item, Native.MF_BYPOSITION) & Native.MF_HILITE) != 0) return Native.GetMenuItemID(submenu, item);
        return 0;
    }

    /// <summary>The submenus with looks, also those in the submenus of the items. Dragging an item makes new ones.</summary>
    private static IEnumerable<nint> Looks(nint menu)
    {
        for (int row = 0; row < Native.GetMenuItemCount(menu); row++)
        {
            nint submenu = Native.GetSubMenu(menu, row);
            if (submenu == 0) continue;
            if (HasLooks(submenu)) yield return submenu;
            else foreach (nint deeper in Looks(submenu)) yield return deeper;
        }
    }

    private static bool HasLooks(nint submenu) => submenu != 0 && MenuCommand.IsAppearance(Native.GetMenuItemID(submenu, 0));
}
