using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

/// <summary>The badges at the top of the README, which the repository draws itself.</summary>
public class BadgeTests
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    /// <summary>Runs a script from .github with PowerShell 7 and returns what it printed.</summary>
    internal static string RunScript(string script, params string[] arguments)
    {
        var start = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in (string[])["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(Repository.Folder, ".github", script), .. arguments]) start.ArgumentList.Add(argument);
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

    [PowerShell7Fact]
    public void A_badge_shows_both_texts_in_capitals()
    {
        var svg = Draw("Tests", "passing");
        Assert.Equal("28", (string?)svg.Attribute("height"));
        Assert.Equal("Tests: passing", (string?)svg.Attribute("aria-label"));
        Assert.Equal("Tests: passing", svg.Element(Svg + "title")?.Value);
        Assert.Equal(["TESTS", "PASSING"], Texts(svg));
        Assert.Equal(["#555b65", "#2ea44f"], svg.Descendants(Svg + "rect").Select(rect => (string?)rect.Attribute("fill")));
    }

    [PowerShell7Fact]
    public void The_badge_is_as_wide_as_its_two_parts_and_the_texts_fit()
    {
        var narrow = Draw("Release", "v1.0.0", "0a7f8f");
        var wide = Draw("Release", "v1.10.0", "0a7f8f");
        AssertFits(narrow);
        AssertFits(wide);
        Assert.True(Number(wide, "width") > Number(narrow, "width"));
    }

    [PowerShell7Theory]
    [InlineData("v1.1.0-beta")]
    [InlineData("ÄÖ#")]
    public void Unknown_characters_still_fit(string value) => AssertFits(Draw("Release", value, "0a7f8f"));

    [PowerShell7Fact]
    public void Text_is_escaped() => Assert.Equal("A & <B>", Texts(Draw("Release", "a & <b>"))[1]);

    /// <summary>A bare repository that stands in for GitHub, and folders of badges to publish into it.</summary>
    private sealed class Remote : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), $"badges-{Guid.NewGuid():N}");
        private string Bare => Path.Combine(_root, "remote.git");

        public Remote()
        {
            Directory.CreateDirectory(_root);
            Git("init", "-q", "--bare", Bare);
        }

        /// <summary>Publishes the given files and returns what the script printed.</summary>
        public string Publish(params (string Name, string Content)[] files)
        {
            string folder = Path.Combine(_root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            foreach (var (name, content) in files) File.WriteAllText(Path.Combine(folder, name), content);
            return RunScript("publish-badges.ps1", "-Folder", folder, "-Remote", Bare);
        }

        /// <summary>The next push is refused, as when another workflow changed the branch at the same moment.</summary>
        public void RefuseNextPush() =>
            File.WriteAllText(Path.Combine(Bare, "hooks", "pre-receive"), "#!/bin/sh\nif [ ! -f refused ]; then touch refused; echo 'busy' >&2; exit 1; fi\n");

        public string[] Files => Git("--git-dir", Bare, "ls-tree", "--name-only", "badges").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        public string Commits => Git("--git-dir", Bare, "rev-list", "--count", "badges");
        public string Head => Git("--git-dir", Bare, "rev-parse", "badges");
        public string Content(string name) => Git("--git-dir", Bare, "show", "badges:" + name);

        public void Dispose()
        {
            foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(_root, recursive: true);
        }

        private static string Git(params string[] arguments)
        {
            var start = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var error = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}: {error.Result}");
            return output.Trim();
        }
    }

    [PowerShell7Fact]
    public void Publishing_creates_the_branch_when_there_is_none()
    {
        using var remote = new Remote();
        remote.Publish(("tests.svg", "<svg/>"));
        Assert.Equal(["tests.svg"], remote.Files);
        Assert.Equal("1", remote.Commits);
    }

    [PowerShell7Fact]
    public void Publishing_keeps_the_other_badges_in_one_commit()
    {
        using var remote = new Remote();
        remote.Publish(("tests.svg", "passing"), ("coverage.svg", "90"));
        remote.Publish(("release.svg", "v1.0.0"));
        remote.Publish(("tests.svg", "failing"));
        Assert.Equal(["coverage.svg", "release.svg", "tests.svg"], remote.Files);
        Assert.Equal("1", remote.Commits);
        Assert.Equal("failing", remote.Content("tests.svg"));
        Assert.Equal("90", remote.Content("coverage.svg"));
    }

    [PowerShell7Fact]
    public void Nothing_is_pushed_when_nothing_changed()
    {
        using var remote = new Remote();
        remote.Publish(("stars.svg", "12"));
        string head = remote.Head;
        Assert.Contains("unchanged", remote.Publish(("stars.svg", "12")));
        Assert.Equal(head, remote.Head);
    }

    [PowerShell7Fact]
    public void A_refused_push_is_tried_again()
    {
        using var remote = new Remote();
        remote.Publish(("tests.svg", "passing"));
        remote.RefuseNextPush();
        remote.Publish(("stars.svg", "12"));
        Assert.Equal(["stars.svg", "tests.svg"], remote.Files);
        Assert.Equal("1", remote.Commits);
    }

    private static string Workflow(string name) => File.ReadAllText(Path.Combine(Repository.Folder, ".github", "workflows", name));

    /// <summary>A shared group would let a new run cancel a waiting one, and the tests would end as cancelled. Publishing copes with the race itself.</summary>
    [Fact]
    public void The_tests_never_wait_for_the_other_badges() => Assert.DoesNotContain("concurrency:", Workflow("tests.yml"));

    /// <summary>Runs that end out of order must not show the result of an older commit.</summary>
    [Fact]
    public void Only_the_newest_commit_of_main_draws_the_tests_badge()
    {
        string tests = Workflow("tests.yml");
        Assert.Contains("commits/main", tests);
        Assert.Contains("$env:GITHUB_SHA", tests);
    }

    /// <summary>A badge in the README that no workflow draws would stay a broken picture.</summary>
    [Fact]
    public void Every_badge_in_the_readme_is_drawn_by_a_workflow()
    {
        string readme = File.ReadAllText(Path.Combine(Repository.Folder, "README.md"));
        string[] badges = Regex.Matches(readme, @"blob/badges/([\w-]+)\.svg\?raw=true").Select(match => match.Groups[1].Value).ToArray();
        Assert.Equal(["tests", "coverage", "release", "downloads"], badges);
        string workflows = string.Join('\n', Directory.GetFiles(Path.Combine(Repository.Folder, ".github", "workflows")).Select(File.ReadAllText));
        // Stars is drawn from the start, the README shows it once there are some.
        Assert.All([.. badges, "stars"], badge => Assert.Matches($@"badge\.ps1 .*\b{badge}\.svg", workflows));
    }

    /// <summary>The support badge never changes, so it is a file of the repository. It still looks like the other badges and leads to Ko-fi.</summary>
    [PowerShell7Fact]
    public void The_support_badge_is_drawn_like_the_others()
    {
        var file = XDocument.Load(Path.Combine(Repository.Folder, "docs", "images", "support.svg")).Root!;
        Assert.Equal(DrawWith("-Label", "Support", "-Value", "Ko-fi", "-Color", "bf3989").ToString(), file.ToString());
        string readme = File.ReadAllText(Path.Combine(Repository.Folder, "README.md"));
        Assert.Contains($"[![Support: Ko-fi](docs/images/support.svg)]({CrgMonitor.SupportPage.Url})", readme);
    }

    [PowerShell7Theory]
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
