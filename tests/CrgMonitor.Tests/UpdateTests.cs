using System.Text;
using CrgMonitor;

/// <summary>Downloads over a real connection, only the server is on this computer.</summary>
public sealed class UpdateTests : IDisposable
{
    private static readonly Version Current = new(1, 0, 0, 0);
    private static readonly string Info = Path.Combine(TestSetup.Folder, "update.txt"), Downloads = Path.Combine(TestSetup.Folder, "update");
    private static readonly byte[] Setup = [.. Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7 >> 3))];

    private readonly FakeReleases _server = new();
    private readonly List<(byte[] Content, string Arguments)> _started = [];

    public UpdateTests() => Clean();

    public void Dispose()
    {
        _server.Dispose();
        Clean();
    }

    private static void Clean()
    {
        Directory.CreateDirectory(TestSetup.Folder);
        File.Delete(Info);
        File.Delete(TestSetup.ErrorLog);
        if (Directory.Exists(Downloads)) Directory.Delete(Downloads, recursive: true);
    }

    private Update Create(Version? current = null, string? key = null, Uri? address = null, bool portable = false) => new(address ?? _server.Address, key ?? TestKey.Public, current ?? Current, (path, arguments) =>
    {
        _started.Add((File.ReadAllBytes(path), arguments));
        Assert.ThrowsAny<IOException>(() => File.WriteAllText(path, "something else")); // nobody can exchange it any more
        return true;
    }, portable);

    private Update CreatePortable() => Create(portable: true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_new_version_is_found_downloaded_and_started(bool redirects)
    {
        _server.Redirects = redirects;
        _server.Publish("1.1.0", Setup);
        var update = Create();
        Assert.True(update.Find());
        Assert.Equal(new(1, 1, 0), update.Available?.Version);
        update.Install(Language.Slovak);
        var (content, arguments) = Assert.Single(_started);
        Assert.Equal(Setup, content);
        Assert.Equal("/SILENT /NORESTART /UPDATE=yes /MERGETASKS=!pawnio /LANG=sk", arguments);

        // The next check removes the installer.
        Assert.True(Directory.Exists(Downloads));
        Assert.True(Create(new(1, 1, 0, 0)).Find());
        Assert.False(Directory.Exists(Downloads));
        Assert.Null(Create(new(1, 1, 0, 0)).Available);
    }

    [Fact]
    public void The_server_learns_nothing_about_the_computer()
    {
        _server.Publish("1.1.0", Setup);
        Create().Install(Language.Slovak);
        Assert.All(_server.Requests, request => Assert.All(request.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1),
            header => Assert.Contains(header.Split(':')[0], (string[])["Connection", "Host", "User-Agent"])));
        Assert.All(_server.Requests, request => Assert.Contains("User-Agent: CrgMonitor\n", request));
    }

    /// <summary>The installer would close the portable copy and put an installed one next to it.</summary>
    [Fact]
    public void A_portable_copy_downloads_its_own_program_and_never_the_installer()
    {
        byte[] program = [.. Setup.Reverse()];
        _server.Publish("1.1.0", Setup, program);
        var update = CreatePortable();
        Assert.True(update.Find());
        Assert.Equal(new(1, 1, 0), update.Available?.Version);
        update.Install(Language.Slovak);
        var (content, arguments) = Assert.Single(_started);
        Assert.Equal(program, content);
        Assert.Equal("", arguments);
        Assert.DoesNotContain(_server.Requests, request => request.Contains("Setup"));
    }

    [Fact]
    public void A_portable_copy_is_not_offered_a_release_without_its_program()
    {
        _server.Publish("1.1.0", Setup);
        var update = CreatePortable();
        Assert.True(update.Find());
        Assert.Null(update.Available);
        Assert.NotNull(Create().Available);
        Assert.ThrowsAny<IOException>(() => update.Install(Language.English));
        Assert.Empty(_started);
    }

    [Fact]
    public void A_portable_program_that_does_not_match_is_never_started()
    {
        _server.Publish("1.1.0", Setup, [1, 2, 3]);
        _server.Files["/releases/download/v1.1.0/CrgMonitorPortable.zip"] = Setup;
        Assert.Contains("checksum", Assert.ThrowsAny<IOException>(() => CreatePortable().Install(Language.English)).Message);
        Assert.Empty(_started);
    }

    [Theory]
    [InlineData("1.0.0", "1.0.0", false)]
    [InlineData("1.0.0", "0.9.9", false)]
    [InlineData("1.10.0", "1.9.0", false)]
    [InlineData("1.9.0", "1.10.0", true)]
    [InlineData("1.0.0", "2.0.0", true)]
    public void Only_a_newer_version_is_offered(string current, string released, bool offered)
    {
        _server.Publish(released, Setup);
        var update = Create(Version.Parse(current + ".0"));
        Assert.True(update.Find());
        Assert.Equal(offered, update.Available is not null);
        if (!offered) Assert.ThrowsAny<IOException>(() => update.Install(Language.English));
        Assert.Empty(_started);
    }

    [Fact]
    public void A_release_signed_by_somebody_else_is_not_offered()
    {
        _server.Publish("1.1.0", Setup);
        var update = Create(key: ""); // also a program built without a key
        Assert.True(update.Find());
        Assert.Null(update.Available);
        Assert.ThrowsAny<IOException>(() => update.Install(Language.English));
        Assert.DoesNotContain(_server.Requests, request => request.Contains("Setup"));
        Assert.Empty(_started);
    }

    [Fact]
    public void An_installer_that_does_not_match_is_never_started()
    {
        _server.Publish("1.1.0", Setup);
        _server.Files["/releases/download/v1.1.0/CrgMonitorSetup.exe"] = [.. Setup, 0];
        Assert.Contains("checksum", Assert.ThrowsAny<IOException>(() => Create().Install(Language.English)).Message);
        Assert.Empty(_started);
    }

    [Fact]
    public void A_download_that_breaks_off_is_never_started()
    {
        _server.Publish("1.1.0", Setup);
        _server.BreaksOff = true;
        Assert.ThrowsAny<IOException>(() => Create().Install(Language.English));
        Assert.Empty(_started);
    }

    [Fact]
    public void A_release_without_an_installer_is_reported()
    {
        _server.Publish("1.1.0", Setup);
        _server.Files.TryRemove("/releases/download/v1.1.0/CrgMonitorSetup.exe", out _);
        Assert.Contains("404", Assert.ThrowsAny<IOException>(() => Create().Install(Language.English)).Message);
        Assert.Empty(_started);
    }

    [Fact]
    public void A_withdrawn_release_is_no_longer_offered()
    {
        _server.Publish("1.1.0", Setup);
        Assert.True(Create().Find());
        Assert.NotNull(Create().Available);
        _server.Files.Clear();
        Assert.True(Create().Find());
        Assert.Null(Create().Available);
    }

    [Theory]
    [InlineData(500)]
    [InlineData(403)]
    public void A_server_with_problems_keeps_the_last_known_version(int status)
    {
        _server.Publish("1.1.0", Setup);
        Assert.True(Create().Find());
        _server.Status = status;
        Assert.False(Create().Find());
        Assert.NotNull(Create().Available);
    }

    [Fact]
    public void Being_offline_is_not_an_error()
    {
        Uri address = _server.Address;
        _server.Dispose();
        Assert.False(Create(address: address).Find());
        Assert.False(File.Exists(TestSetup.ErrorLog));
        Assert.ThrowsAny<IOException>(() => Create(address: address).Install(Language.English));
    }

    [Fact]
    public void A_sign_in_page_of_a_hotel_is_ignored()
    {
        _server.Files["/releases/latest/download/update.txt"] = Encoding.UTF8.GetBytes("<html>Please sign in</html>");
        Assert.True(Create().Find());
        Assert.Null(Create().Available);
        _server.Files["/releases/latest/download/update.txt"] = new byte[100_000];
        Assert.False(Create().Find());
        Assert.Null(Create().Available);
    }

    [Fact]
    public void A_damaged_or_locked_file_is_not_an_error()
    {
        File.WriteAllBytes(Info, new byte[5000]);
        Assert.Null(Create().Available);
        File.WriteAllText(Info, TestKey.Sign("1.1.0", new('a', 64)));
        Assert.NotNull(Create().Available);
        using (File.Open(Info, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Null(Create().Available);
            Assert.False(Create().Find());
        }
    }

    [Fact]
    public void A_download_has_to_end_in_time()
    {
        _server.Publish("1.1.0", Setup);
        Assert.Contains("longer", Assert.Throws<IOException>(() => Http.Get(new(_server.Address, "download/v1.1.0/CrgMonitorSetup.exe"), Stream.Null, Setup.Length, maxSeconds: -1)).Message);
        Assert.Contains("longer", Assert.Throws<IOException>(() => Http.Get(new(_server.Address, "download/v1.1.0/CrgMonitorSetup.exe"), Stream.Null, Setup.Length - 1, maxSeconds: 60)).Message);
        Assert.Equal(200, Http.Get(new(_server.Address, "download/v1.1.0/CrgMonitorSetup.exe"), Stream.Null, Setup.Length, maxSeconds: 60));
    }

    [Fact]
    public void A_server_that_sends_a_byte_now_and_then_is_given_up()
    {
        _server.Publish("1.1.0", Setup);
        _server.Drips = true;
        var time = System.Diagnostics.Stopwatch.StartNew();
        Assert.Contains("longer", Assert.Throws<IOException>(() => Http.Get(new(_server.Address, "download/v1.1.0/CrgMonitorSetup.exe"), Stream.Null, Setup.Length, maxSeconds: 1)).Message);
        Assert.InRange(time.Elapsed.TotalSeconds, 1, 5);
    }

    /// <summary>The names have to be the ones in the installer script, otherwise it would ask or use English.</summary>
    [Fact]
    public void The_installer_knows_every_language()
    {
        string script = File.ReadAllText(Path.Combine(Repository.Folder, "installer", "CrgMonitor.iss"));
        foreach (var language in Enum.GetValues<Language>())
            Assert.Contains($"Name: \"{Update.SetupArguments(language).Split("/LANG=")[1]}\"; MessagesFile", script);
        Assert.Contains("Name: \"pawnio\"", script);
        Assert.Contains("{param:update|no}') = 'yes'", script);
    }

    /// <summary>What a check that the user asked for shows, and how it ends.</summary>
    private static (string Shown, int Code) Check(Update update, bool yes = false)
    {
        var shown = new List<string>();
        bool Show(string kind, string text)
        {
            shown.Add($"{kind}: {text}");
            return yes;
        }
        int code = update.Check(MenuTexts.For(Language.English), text => Show("tell", text), text => Show("warn", text), text => Show("ask", text), () => 42);
        return (Assert.Single(shown), code);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 42)] // the code of the installation
    public void A_check_by_hand_asks_before_it_installs_a_new_version(bool yes, int code)
    {
        _server.Publish("1.1.0", Setup);
        Assert.Equal(("ask: Version 1.1.0 is available. Do you want to update now?", code), Check(Create(), yes));
        Assert.Empty(_started); // that is the job of the installation
    }

    [Theory]
    [InlineData("1.0.0")]
    [InlineData("0.9.0")]
    public void A_check_by_hand_says_that_there_is_nothing_newer(string released)
    {
        _server.Publish(released, Setup);
        Assert.Equal(("tell: You have the latest version.", 0), Check(Create()));
    }

    [Fact]
    public void A_check_by_hand_never_calls_an_unknown_state_the_latest_version()
    {
        var failed = ("warn: Could not check for updates. Please try again later.", 1);
        _server.Publish("1.1.0", Setup);
        Assert.Equal(failed, Check(Create(key: "")));
        Uri address = _server.Address;
        _server.Dispose();
        Assert.Equal(failed, Check(Create(address: address))); // offline, and the file from the last time is still there
    }

    [Fact]
    public void Knows_its_own_version() =>
        Assert.Contains($"<Version>{Update.CurrentVersionText}</Version>", File.ReadAllText(Path.Combine(Repository.Folder, "Directory.Build.props")));
}
