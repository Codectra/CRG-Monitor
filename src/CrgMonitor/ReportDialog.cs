using System.Runtime.InteropServices;
using CrgMonitor.Core;
using static CrgMonitor.DialogTemplate;

namespace CrgMonitor;

/// <summary>A window with the report about the computer. One button opens a page where it can be sent to the author, another one copies it.</summary>
internal static unsafe class ReportDialog
{
    /// <summary>Close has the number of Cancel, so that Esc and the cross close the window too.</summary>
    public const int CopyId = 3, CloseId = 2, ProblemId = 4, TextId = 100;
    private const uint MultiLine = 0x4, AutoVerticalScroll = 0x40, ReadOnly = 0x800, VerticalScroll = 0x200000;
    private const uint StandardClasses = 0x4000;

    private static string s_report = "";
    private static MenuTexts s_texts = MenuTexts.For(Language.English);
    private static Action s_tell = () => { };

    /// <param name="tell">Opens the page where the person can write to the author.</param>
    public static void Show(nint owner, MenuTexts texts, string report, Action tell)
    {
        s_tell = tell;
        s_report = report;
        s_texts = texts;
        Native.InitCommonControlsEx(new(sizeof(InitCommonControls), StandardClasses));
        fixed (byte* template = BuildTemplate(texts))
        {
            if (Native.DialogBoxIndirectParamW(Native.GetModuleHandleW(0), template, owner, &Procedure, 0) == -1)
                ErrorLog.Write(new InvalidOperationException($"Cannot open the window with the report, error {Marshal.GetLastSystemError()}."));
        }
    }

    /// <summary>False when another program keeps the clipboard busy.</summary>
    internal static bool Copy(nint owner, string text)
    {
        for (int attempt = 1; !Native.OpenClipboard(owner); attempt++)
        {
            if (attempt == 5) return false;
            Thread.Sleep(50);
        }
        try
        {
            Native.EmptyClipboard();
            nint memory = Native.GlobalAlloc(Native.GMEM_MOVEABLE, (nuint)((text.Length + 1) * sizeof(char)));
            if (memory == 0) return false;
            char* target = (char*)Native.GlobalLock(memory);
            if (target == null)
            {
                Native.GlobalFree(memory);
                return false;
            }
            text.CopyTo(new Span<char>(target, text.Length));
            target[text.Length] = '\0';
            Native.GlobalUnlock(memory);
            if (Native.SetClipboardData(Native.CF_UNICODETEXT, memory) != 0) return true;
            Native.GlobalFree(memory);
            return false;
        }
        finally { Native.CloseClipboard(); }
    }

    [UnmanagedCallersOnly]
    private static nint Procedure(nint dialog, uint message, nint wParam, nint lParam)
    {
        try
        {
            switch (message)
            {
                case Native.WM_INITDIALOG:
                    Native.SetDlgItemTextW(dialog, TextId, s_report);
                    Native.SetForegroundWindow(dialog);
                    Native.SetFocus(Native.GetDlgItem(dialog, CopyId)); // in the text all of it would be selected
                    return 0; // The focus is already set.
                case Native.WM_COMMAND when (wParam & 0xFFFF) == CopyId:
                    // Otherwise the person would paste what was in the clipboard before, maybe something private.
                    if (!Copy(dialog, s_report)) Native.MessageBoxW(dialog, s_texts.CopyFailed, s_texts.PcDetails, Native.MB_ICONWARNING);
                    return 1;
                case Native.WM_COMMAND when (wParam & 0xFFFF) == ProblemId:
                    s_tell();
                    return 1;
                case Native.WM_COMMAND when (wParam & 0xFFFF) == CloseId:
                    Native.EndDialog(dialog, 0);
                    return 1;
            }
        }
        catch (Exception e) { ErrorLog.Write(e); }
        return 0;
    }

    private static byte[] BuildTemplate(MenuTexts texts)
    {
        const short width = 260, height = 170, margin = 7, button = 50, wideButton = 130, buttonHeight = 14;
        const int buttonTop = height - margin - buttonHeight;
        var template = new DialogTemplate(Popup | Caption | SystemMenu | ModalFrame | SetFont | AtMouse, 4, width, height, texts.PcDetails);
        template.Control(EditClass, TabStop | Border | MultiLine | AutoVerticalScroll | ReadOnly | VerticalScroll, TextId, margin, margin, width - 2 * margin, buttonTop - 2 * margin, "");
        template.Control(ButtonClass, TabStop, ProblemId, margin, buttonTop, wideButton, buttonHeight, texts.ReportProblem);
        template.Control(ButtonClass, TabStop | DefaultButton, CopyId, width - margin - 2 * button - 4, buttonTop, button, buttonHeight, texts.Copy);
        template.Control(ButtonClass, TabStop, CloseId, width - margin - button, buttonTop, button, buttonHeight, texts.Close);
        return template.ToArray();
    }
}
