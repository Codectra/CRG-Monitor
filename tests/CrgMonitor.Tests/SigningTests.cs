using System.Diagnostics;

/// <summary>Only the author needs PowerShell 7, and the build server has it.</summary>
internal sealed class PowerShell7FactAttribute : FactAttribute
{
    public PowerShell7FactAttribute()
    {
        if (!PowerShell7.Found) Skip = PowerShell7.Missing;
    }
}

internal sealed class PowerShell7TheoryAttribute : TheoryAttribute
{
    public PowerShell7TheoryAttribute()
    {
        if (!PowerShell7.Found) Skip = PowerShell7.Missing;
    }
}

internal static class PowerShell7
{
    public const string Missing = "PowerShell 7 is not installed.";
    public static bool Found => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Any(folder => File.Exists(Path.Combine(folder.Trim('"'), "pwsh.exe")));
}

/// <summary>Runs the scripts of the author with a key made only for the test.</summary>
public sealed class SigningTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("CrgMonitorSigning").FullName;

    private string Key => Path.Combine(_folder, "key.pem");
    private string Source => Path.Combine(_folder, "UpdateKey.cs");
    private string Setup => Path.Combine(_folder, "setup's file.exe");

    public SigningTests()
    {
        File.WriteAllText(Source, "x = 1; Public = \"\"; y = 2;");
        File.WriteAllText(Setup, "installer");
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static (int Code, string Output) Run(string script, string arguments, string password = "only for a test")
    {
        string path = Path.Combine(Repository.Folder, "installer", script);
        var start = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (string argument in (string[])["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", $"& '{path.Replace("'", "''")}' {arguments} -Password (ConvertTo-SecureString '{password}' -AsPlainText -Force)"]) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd() + errors.Result;
        process.WaitForExit();
        return (process.ExitCode, output);
    }

    private static string Quote(string path) => $"'{path.Replace("'", "''")}'";

    private (int Code, string Output) CreateKey() => Run("new-update-key.ps1", $"-Key {Quote(Key)} -Source {Quote(Source)}");

    private (int Code, string Output) Sign(string password = "only for a test") =>
        Run("sign-update.ps1", $"-Setup {Quote(Setup)} -Version 1.2.3 -Key {Quote(Key)} -Source {Quote(Source)}", password);

    [PowerShell7Fact]
    public void The_program_accepts_what_the_scripts_sign()
    {
        var (code, output) = CreateKey();
        Assert.True(code == 0, output);
        string[] parts = File.ReadAllText(Source).Split('"');
        Assert.Equal(("x = 1; Public = ", "; y = 2;"), (parts[0], parts[2]));
        Assert.StartsWith("-----BEGIN ENCRYPTED PRIVATE KEY-----", File.ReadAllText(Key));

        // The installer was built before the key.
        File.SetLastWriteTimeUtc(Setup, DateTime.UtcNow.AddHours(-1));
        Assert.Contains("build.ps1", Sign().Output);
        Assert.False(File.Exists(Path.Combine(_folder, "update.txt")));
        File.SetLastWriteTimeUtc(Setup, DateTime.UtcNow);

        (code, output) = Sign();
        Assert.True(code == 0, output);
        var update = UpdateInfo.Read(File.ReadAllText(Path.Combine(_folder, "update.txt")), parts[1]);
        Assert.Equal(new UpdateInfo(new(1, 2, 3), Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("installer"u8))), update);

        // A second key would cut off everybody who has the program already.
        string key = File.ReadAllText(Key);
        Assert.NotEqual(0, CreateKey().Code);
        Assert.Equal(key, File.ReadAllText(Key));
        File.Delete(Key);
        Assert.NotEqual(0, CreateKey().Code);
        Assert.False(File.Exists(Key));
    }

    [PowerShell7Fact]
    public void Nothing_is_signed_with_a_wrong_password_or_key()
    {
        Assert.Equal(0, CreateKey().Code);
        Assert.NotEqual(0, Sign(password: "something else").Code);
        File.WriteAllText(Source, "Public = \"AAAA\";");
        Assert.Contains("another key", Sign().Output);
        Assert.False(File.Exists(Path.Combine(_folder, "update.txt")));
    }
}
