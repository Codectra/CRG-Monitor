namespace CrgMonitor.Core;

/// <summary>A new issue on GitHub with what the person wrote and the report about the computer. Nothing is sent before they confirm it on that page.</summary>
public static class Issue
{
    /// <summary>Windows does not open an address longer than about 2080 letters. Letters other than English ones take six or nine of them.</summary>
    public const int LongestAddress = 2000;

    private const string Hint = "<!-- Write it here, in any language. A picture helps too. -->\n";

    public static string Body(string message, string report)
    {
        message = message.Trim();
        return ("**What does not work?**\n\n" + (message.Length > 0 ? message : Hint) + "\n\n**About this PC**\n\n```\n" + report + "\n```\n").ReplaceLineEndings("\n");
    }

    /// <summary>The same for an email or another place without formatting.</summary>
    public static string PlainText(string message, string report)
    {
        message = message.Trim();
        return message.Length > 0 ? message + "\r\n\r\n" + report : report;
    }

    /// <param name="body">Empty when the person pastes the text themself.</param>
    public static string Address(string title, string body) =>
        "https://github.com/Codectra/CRG-Monitor/issues/new?title=" + Escape(title) + (body.Length > 0 ? "&body=" + Escape(body) : "");

    private static string Escape(string text) => Uri.EscapeDataString(text).Replace("%20", "+");
}
