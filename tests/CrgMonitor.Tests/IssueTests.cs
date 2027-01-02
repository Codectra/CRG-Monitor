public class IssueTests
{
    private const string Report = "CRG Monitor 1.0.0\r\nCPU: AMD Ryzen 7 9800X3D 8-Core Processor – 72.0 °C";

    /// <summary>What GitHub reads from the address and puts into the new issue.</summary>
    private static Dictionary<string, string> Read(string address)
    {
        const string page = "https://github.com/Codectra/CRG-Monitor/issues/new?";
        Assert.StartsWith(page, address);
        Assert.All(address, letter => Assert.InRange(letter, '!', '~'));
        return address[page.Length..].Split('&').Select(part => part.Split('=')).ToDictionary(part => part[0], part => Uri.UnescapeDataString(part[1].Replace('+', ' ')));
    }

    [Fact]
    public void The_address_carries_the_title_and_the_text()
    {
        const string title = "Problem on GE72 & Co. #1 + 50%=?", body = "Nejde mi teplota, čo s tým?\nA & B = C + 100 % #1 °C";
        var filled = Read(Issue.Address(title, body));
        Assert.Equal(["title", "body"], filled.Keys);
        Assert.Equal((title, body), (filled["title"], filled["body"]));
        Assert.Equal(["title"], Read(Issue.Address(title, "")).Keys);
    }

    [Fact]
    public void The_message_of_the_person_is_above_the_report()
    {
        Assert.Equal(
            "**What does not work?**\n\nThe strip is gone.\nAfter sleep.\n\n**About this PC**\n\n```\nCRG Monitor 1.0.0\nCPU: AMD Ryzen 7 9800X3D 8-Core Processor – 72.0 °C\n```\n",
            Issue.Body("  The strip is gone.\r\nAfter sleep.\r\n\r\n", Report));
    }

    /// <summary>The comment is seen only while the issue is being written.</summary>
    [Fact]
    public void Without_a_message_the_issue_says_where_to_write_it()
    {
        string body = Issue.Body(" \r\n", Report);
        Assert.StartsWith("**What does not work?**\n\n<!-- ", body);
        Assert.Contains(" -->\n\n", body);
        Assert.EndsWith(Issue.Body("x", Report).Split("\n\nx")[1], body);
    }

    [Fact]
    public void The_copied_text_has_the_message_too()
    {
        Assert.Equal(Report, Issue.PlainText(" \r\n", Report));
        Assert.Equal("The strip is gone.\r\n\r\n" + Report, Issue.PlainText("The strip is gone.\r\n", Report));
    }
}
