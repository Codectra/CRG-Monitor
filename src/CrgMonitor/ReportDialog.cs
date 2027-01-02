using System.Runtime.InteropServices;
using CrgMonitor.Core;
using static CrgMonitor.DialogTemplate;

namespace CrgMonitor;

/// <summary>
/// A window with the report about the computer, above it the person can write what does not work.
/// One button opens a page where both can be sent to the author, another one copies them.
/// </summary>
internal static unsafe class ReportDialog
{
    /// <summary>Close has the number of Cancel, so that Esc and the cross close the window too.</summary>
    public const int CopyId = 3, CloseId = 2, SendId = 4, TextId = 100, MessageId = 101, QuestionId = 102, NoteId = 103;
    private const uint MultiLine = 0x4, AutoVerticalScroll = 0x40, ReadOnly = 0x800, WantReturn = 0x1000, VerticalScroll = 0x200000;
    private const uint EM_LIMITTEXT = 0xC5;
    private const int LongestMessage = 5000;
    private const uint StandardClasses = 0x4000;

    private static string s_report = "";
    private static MenuTexts s_texts = MenuTexts.For(Language.English);
    private static string s_issueTitle = "";
    private static Action<string> s_openPage = _ => { };

    /// <param name="openPage">Shows the address of a new issue in the browser.</param>
    public static void Show(nint owner, MenuTexts texts, string report, string issueTitle, Action<string> openPage)
    {
        (s_issueTitle, s_openPage) = (issueTitle, openPage);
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

    /// <summary>The words of the menu. The dots there only tell that a window opens.</summary>
    public static string Title(MenuTexts texts) => texts.ReportProblem.TrimEnd('…');

    private static string Message(nint dialog)
    {
        var text = new char[LongestMessage + 1];
        fixed (char* start = text) return new(start, 0, (int)Native.GetDlgItemTextW(dialog, MessageId, start, text.Length));
    }

    /// <summary>Without a word about a failure the person would paste what was in the clipboard before, maybe something private.</summary>
    private static bool CopyOrSay(nint dialog, string text)
    {
        bool copied = Copy(dialog, text);
        if (!copied) Native.MessageBoxW(dialog, s_texts.CopyFailed, Title(s_texts), Native.MB_ICONWARNING);
        return copied;
    }

    private static void Send(nint dialog)
    {
        string body = Issue.Body(Message(dialog), s_report), address = Issue.Address(s_issueTitle, body);
        if (address.Length > Issue.LongestAddress)
        {
            if (!CopyOrSay(dialog, body.ReplaceLineEndings("\r\n"))) return;
            Native.MessageBoxW(dialog, s_texts.TooLongToSend, Title(s_texts), Native.MB_ICONINFORMATION);
            address = Issue.Address(s_issueTitle, "");
        }
        s_openPage(address);
    }

    [UnmanagedCallersOnly]
    private static nint Procedure(nint dialog, uint message, nint wParam, nint lParam)
    {
        try
        {
            switch (message)
            {
                case Native.WM_INITDIALOG:
                    Native.SendDlgItemMessageW(dialog, MessageId, EM_LIMITTEXT, LongestMessage, 0);
                    Native.SetDlgItemTextW(dialog, TextId, s_report);
                    Native.SetForegroundWindow(dialog);
                    Native.SetFocus(Native.GetDlgItem(dialog, MessageId));
                    return 0; // The focus is already set.
                case Native.WM_COMMAND when (wParam & 0xFFFF) == CopyId:
                    CopyOrSay(dialog, Issue.PlainText(Message(dialog), s_report));
                    return 1;
                case Native.WM_COMMAND when (wParam & 0xFFFF) == SendId:
                    Send(dialog);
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
        const short width = 260, margin = 7, inside = width - 2 * margin, line = 9, messageHeight = 42, reportHeight = 104, button = 50, sendButton = 92, buttonHeight = 14, space = 4;
        const int messageTop = margin + line + 2, reportTop = messageTop + messageHeight + margin, noteTop = reportTop + reportHeight + margin, buttonTop = noteTop + 2 * line + space;
        const uint textBox = TabStop | Border | MultiLine | AutoVerticalScroll | VerticalScroll;
        var template = new DialogTemplate(Popup | Caption | SystemMenu | ModalFrame | SetFont | AtMouse, 7, width, buttonTop + buttonHeight + margin, Title(texts));
        template.Control(StaticClass, 0, QuestionId, margin, margin, inside, line, texts.WhatFails);
        template.Control(EditClass, textBox | WantReturn, MessageId, margin, messageTop, inside, messageHeight, "");
        template.Control(EditClass, textBox | ReadOnly, TextId, margin, reportTop, inside, reportHeight, "");
        template.Control(StaticClass, 0, NoteId, margin, noteTop, inside, 2 * line, texts.SendNote);
        template.Control(ButtonClass, TabStop | DefaultButton, SendId, width - margin - 2 * (button + space) - sendButton, buttonTop, sendButton, buttonHeight, texts.SendToGitHub);
        template.Control(ButtonClass, TabStop, CopyId, width - margin - 2 * button - space, buttonTop, button, buttonHeight, texts.Copy);
        template.Control(ButtonClass, TabStop, CloseId, width - margin - button, buttonTop, button, buttonHeight, texts.Close);
        return template.ToArray();
    }
}
