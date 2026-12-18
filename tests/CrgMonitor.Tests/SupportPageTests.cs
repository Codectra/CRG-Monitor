using CrgMonitor;

public class SupportPageTests
{
    [Fact]
    public void The_menu_leads_to_the_ko_fi_page_of_the_project() =>
        Assert.Equal("https://ko-fi.com/codectra", SupportPage.Url);

    /// <summary>The Sponsor button on GitHub leads to the same page as the menu.</summary>
    [Fact]
    public void GitHub_offers_the_same_page()
    {
        string funding = File.ReadAllText(Path.Combine(Repository.Folder, ".github", "FUNDING.yml"));
        Assert.Contains("ko_fi: " + SupportPage.Url.Split('/')[^1], funding.Split('\n').Select(line => line.Trim()));
    }

    [Fact]
    public void The_readme_links_to_the_same_page() =>
        Assert.Contains($"({SupportPage.Url})", File.ReadAllText(Path.Combine(Repository.Folder, "README.md")));
}
