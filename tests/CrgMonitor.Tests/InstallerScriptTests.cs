using System.Text.RegularExpressions;

/// <summary>The installer itself is tried out only on the computers of GitHub Actions, by installer\test-install.ps1.</summary>
public class InstallerScriptTests
{
    private static readonly string Script = File.ReadAllText(Path.Combine(Repository.Folder, "installer", "CrgMonitor.iss"));

    /// <summary>Without a text in its language the installer would stop with an error just when it has something to say.</summary>
    [Fact]
    public void Every_message_is_there_in_every_language()
    {
        var languages = Regex.Matches(Script, "^Name: \"(\\w+)\"; MessagesFile", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToArray();
        var used = Regex.Matches(Script, @"CustomMessage\('(\w+)'\)|\{cm:(\w+)\}").Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Distinct().ToArray();
        Assert.Equal(13, languages.Length);
        Assert.Contains("PawnIoTask", used);
        foreach (string message in used)
            foreach (string language in languages)
                Assert.True(Regex.IsMatch(Script, $@"^{language}\.{message}=\S", RegexOptions.Multiline), $"{language}.{message} is missing.");
    }

    /// <summary>Other programs may use the driver too. Only a person is asked, and only about a driver that came with CRG Monitor.</summary>
    [Fact]
    public void The_uninstaller_offers_to_remove_only_the_PawnIO_it_installed()
    {
        Assert.Contains("CustomMessage('RemovePawnIo'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2", Script);
        Assert.Contains("if not Result and not UninstallSilent then", Script);
        Assert.Contains("RegWriteStringValue(HKLM64, OurKey, 'PawnIO', 'installed')", Script);
    }
}
