using System.Diagnostics;
using System.Globalization;
using System.Xml.Linq;

/// <summary>The badges at the top of the README, which the repository draws itself.</summary>
public class BadgeTests
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    /// <summary>Runs a script from .github with PowerShell 7 and returns what it printed.</summary>
    internal static string RunScript(string script, params string[] arguments)
    {
        var start = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in (string[])["-NoProfile", "-NonInteractive", "-File", Path.Combine(Repository.Folder, ".github", script), .. arguments]) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"{script} ended with {process.ExitCode}: {error.Result}");
        return output;
    }

    private static XElement Draw(string label, string value, string color = "2ea44f") => DrawWith("-Label", label, "-Value", value, "-Color", color);

    private static XElement DrawWith(params string[] arguments)
    {
        string file = Path.Combine(Path.GetTempPath(), $"badge-{Guid.NewGuid():N}.svg");
        try
        {
            RunScript("badge.ps1", [.. arguments, "-Path", file]);
            return XDocument.Load(file).Root!;
        }
        finally { File.Delete(file); }
    }

    private static string[] Texts(XElement svg) => svg.Descendants(Svg + "text").Select(text => text.Value).ToArray();

    private static double Number(XElement element, string attribute) => double.Parse((string)element.Attribute(attribute)!, CultureInfo.InvariantCulture);

    private static double[] Widths(XElement svg) => svg.Descendants(Svg + "rect").Select(rect => Number(rect, "width")).ToArray();

    /// <summary>The badge is as wide as its two parts, and each text fits into its part with room to spare and stands in its middle.</summary>
    private static void AssertFits(XElement svg)
    {
        double[] parts = Widths(svg);
        var texts = svg.Descendants(Svg + "text").ToArray();
        Assert.Equal(2, parts.Length);
        Assert.Equal(parts.Sum(), Number(svg, "width"));
        for (int i = 0; i < 2; i++)
        {
            double length = Number(texts[i], "textLength");
            Assert.True(length >= 5 * texts[i].Value.Length, $"{texts[i].Value} is only {length} wide.");
            Assert.True(length + 16 <= parts[i], $"{texts[i].Value} ({length}) does not fit into {parts[i]}.");
            Assert.Equal(parts.Take(i).Sum() + parts[i] / 2, Number(texts[i], "x"), 1);
        }
    }

    [Fact]
    public void A_badge_shows_both_texts_in_capitals()
    {
        var svg = Draw("Tests", "passing");
        Assert.Equal("28", (string?)svg.Attribute("height"));
        Assert.Equal("Tests: passing", (string?)svg.Attribute("aria-label"));
        Assert.Equal("Tests: passing", svg.Element(Svg + "title")?.Value);
        Assert.Equal(["TESTS", "PASSING"], Texts(svg));
        Assert.Equal(["#555b65", "#2ea44f"], svg.Descendants(Svg + "rect").Select(rect => (string?)rect.Attribute("fill")));
    }

    [Fact]
    public void The_badge_is_as_wide_as_its_two_parts_and_the_texts_fit()
    {
        var narrow = Draw("Release", "v1.0.0", "0a7f8f");
        var wide = Draw("Release", "v1.10.0", "0a7f8f");
        AssertFits(narrow);
        AssertFits(wide);
        Assert.True(Number(wide, "width") > Number(narrow, "width"));
    }

    [Theory]
    [InlineData("v1.1.0-beta")]
    [InlineData("ÄÖ#")]
    public void Unknown_characters_still_fit(string value) => AssertFits(Draw("Release", value, "0a7f8f"));

    [Fact]
    public void Text_is_escaped() => Assert.Equal("A & <B>", Texts(Draw("Release", "a & <b>"))[1]);

    [Theory]
    [InlineData(0, "0")]
    [InlineData(999, "999")]
    [InlineData(1000, "1K")]
    [InlineData(1234, "1.2K")]
    [InlineData(9950, "10K")]
    [InlineData(12345, "12K")]
    [InlineData(999999, "1M")]
    [InlineData(1234567, "1.2M")]
    public void Counts_are_shortened(long count, string shown)
    {
        var svg = DrawWith("-Label", "Downloads", "-Count", count.ToString(CultureInfo.InvariantCulture), "-Color", "1f6feb");
        Assert.Equal(shown, Texts(svg)[1]);
        Assert.Equal("Downloads: " + shown, (string?)svg.Attribute("aria-label"));
    }
}
