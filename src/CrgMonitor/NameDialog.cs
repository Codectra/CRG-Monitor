using System.Runtime.InteropServices;
using CrgMonitor.Core;
using static CrgMonitor.DialogTemplate;

namespace CrgMonitor;

/// <summary>A small window that asks for the name of a temperature.</summary>
internal static unsafe class NameDialog
{
    private const int OkId = 1, CancelId = 2, EditId = 100;
    private const uint EM_SETSEL = 0xB1, EM_LIMITTEXT = 0xC5;
    private const uint AutoScroll = 0x80;
    private const uint StandardClasses = 0x4000;

    private static string s_name = "";
    private static string? s_result;

    /// <summary>Returns null when the user cancels.</summary>
    /// <param name="sensor">Describes what is being named.</param>
    public static string? Ask(nint owner, MenuTexts texts, string sensor, string name)
    {
        (s_name, s_result) = (name, null);
        Native.InitCommonControlsEx(new(sizeof(InitCommonControls), StandardClasses));
        fixed (byte* template = BuildTemplate(texts, sensor))
        {
            if (Native.DialogBoxIndirectParamW(Native.GetModuleHandleW(0), template, owner, &Procedure, 0) == -1)
                ErrorLog.Write(new InvalidOperationException($"Cannot open the name window, error {Marshal.GetLastSystemError()}."));
        }
        return s_result;
    }

    [UnmanagedCallersOnly]
    private static nint Procedure(nint dialog, uint message, nint wParam, nint lParam)
    {
        try
        {
            switch (message)
            {
                case Native.WM_INITDIALOG:
                    Native.SendDlgItemMessageW(dialog, EditId, EM_LIMITTEXT, StripEntry.MaxNameLength, 0);
                    Native.SetDlgItemTextW(dialog, EditId, s_name);
                    Native.SendDlgItemMessageW(dialog, EditId, EM_SETSEL, 0, -1);
                    Native.SetForegroundWindow(dialog);
                    Native.SetFocus(Native.GetDlgItem(dialog, EditId));
                    return 0; // The focus is already set.
                case Native.WM_COMMAND when (wParam & 0xFFFF) == OkId:
                    char* text = stackalloc char[64];
                    s_result = new string(text, 0, (int)Native.GetDlgItemTextW(dialog, EditId, text, 64));
                    Native.EndDialog(dialog, 1);
                    return 1;
                case Native.WM_COMMAND when (wParam & 0xFFFF) == CancelId:
                    Native.EndDialog(dialog, 0);
                    return 1;
            }
        }
        catch (Exception e) { ErrorLog.Write(e); }
        return 0;
    }

    private static byte[] BuildTemplate(MenuTexts texts, string sensor)
    {
        const short width = 170, height = 72, margin = 7, button = 50;
        var template = new DialogTemplate(Popup | Caption | SystemMenu | ModalFrame | SetFont | AtMouse, 5, width, height, "CRG Monitor");
        template.Control(StaticClass, 0, -1, margin, 7, width - 2 * margin, 9, sensor.Replace("&", "&&"));
        template.Control(StaticClass, 0, -1, margin, 25, 40, 9, texts.NameLabel + ":");
        template.Control(EditClass, TabStop | Border | AutoScroll, EditId, margin + 42, 23, width - 2 * margin - 42, 13, "");
        template.Control(ButtonClass, TabStop | DefaultButton, OkId, width - margin - 2 * button - 4, 50, button, 14, "OK");
        template.Control(ButtonClass, TabStop, CancelId, width - margin - button, 50, button, 14, texts.Cancel);
        return template.ToArray();
    }
}
