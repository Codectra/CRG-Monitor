namespace CrgMonitor;

/// <summary>The page where people can support the project. The browser opens it, the app itself connects nowhere.</summary>
internal static class SupportPage
{
    public const string Url = "https://ko-fi.com/codectra";

    public static void Open()
    {
        if (!Native.OpenInBrowser(Url)) ErrorLog.Write(new InvalidOperationException($"Windows cannot open {Url}."));
    }
}
