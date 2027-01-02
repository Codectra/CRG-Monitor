namespace CrgMonitor;

/// <summary>Messages of the short processes that the strip starts. They have no window of their own.</summary>
internal static class Message
{
    public static void Tell(string text) => Show(text, Native.MB_ICONINFORMATION);

    public static void Warn(string text) => Show(text, Native.MB_ICONWARNING);

    public static bool Ask(string question) => Show(question, Native.MB_YESNO | Native.MB_ICONQUESTION) == Native.IDYES;

    private static int Show(string text, uint type) => Native.MessageBoxW(0, text, "CRG Monitor", type | Native.MB_SETFOREGROUND);
}
