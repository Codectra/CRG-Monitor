using CrgMonitor;
using Microsoft.Win32;

public class AppDataTests
{
    public AppDataTests()
    {
        if (Directory.Exists(TestSetup.Folder)) Directory.Delete(TestSetup.Folder, recursive: true);
    }

    [Fact]
    public void Settings_survive_a_restart()
    {
        Assert.Equal(new AppSettings().Serialize(), SettingsStore.Load().Serialize());
        var settings = new AppSettings { Style = StripStyle.Vertical, Language = Language.Slovak };
        settings.Add("disk:A", "Systém");
        SettingsStore.Save(settings);
        Assert.Equal(settings.Serialize(), SettingsStore.Load().Serialize());
        Assert.Equal(["settings.ini"], Directory.GetFiles(TestSetup.Folder).Select(Path.GetFileName));
    }

    [Fact]
    public void Settings_locked_for_a_moment_are_not_replaced_by_defaults()
    {
        SettingsStore.Save(new() { Style = StripStyle.Columns });
        using var file = new FileStream(TestSetup.Settings, FileMode.Open, FileAccess.ReadWrite, FileShare.None); // a backup or an antivirus
        int waits = 0;
        var settings = SettingsStore.Load(() => { if (++waits == 5) file.Dispose(); });
        Assert.Equal((StripStyle.Columns, 5), (settings.Style, waits));
    }

    [Fact]
    public void Settings_locked_for_long_are_not_overwritten_by_the_first_start()
    {
        SettingsStore.Save(new() { Style = StripStyle.Columns });
        using var file = new FileStream(TestSetup.Settings, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var settings = SettingsStore.Load(() => { });
        Assert.Equal(StripStyle.Line, settings.Style);
        Assert.True(settings.FirstRunDone);
        Assert.False(settings.OfferDisk([new("disk:A", 40)]));
    }

    [Fact]
    public void Settings_that_cannot_be_read_or_saved_do_not_stop_the_program()
    {
        Directory.CreateDirectory(TestSetup.Settings); // a folder instead of a file
        File.WriteAllText(Path.Combine(TestSetup.Settings, "file"), "");
        Assert.Equal(StripStyle.Line, SettingsStore.Load().Style);
        SettingsStore.Save(new());
        Assert.True(File.Exists(TestSetup.ErrorLog));
    }

    [Fact]
    public void Each_error_is_written_once_even_when_several_of_them_take_turns()
    {
        string id = Guid.NewGuid().ToString();
        for (int i = 0; i < 10; i++)
        {
            ErrorLog.Write(new InvalidOperationException("First " + id));
            ErrorLog.Write(new InvalidOperationException("Second " + id));
        }
        Assert.Equal(2, File.ReadAllText(TestSetup.ErrorLog).Split(id).Length - 1);
    }

    [Fact]
    public void The_error_log_starts_again_when_it_is_too_large()
    {
        Directory.CreateDirectory(TestSetup.Folder);
        File.WriteAllText(TestSetup.ErrorLog, new string('x', 70_000));
        ErrorLog.Write(new InvalidOperationException("New " + Guid.NewGuid()));
        Assert.InRange(new FileInfo(TestSetup.ErrorLog).Length, 1, 1000);
    }

    [Fact]
    public void Starting_with_windows_can_be_switched_on_and_off()
    {
        Autostart.Enabled = false;
        Assert.False(Autostart.Enabled);
        Autostart.Enabled = true;
        Assert.True(Autostart.Enabled);
        using (var key = Registry.CurrentUser.OpenSubKey(Autostart.RunKey)!)
            Assert.Equal($"\"{Environment.ProcessPath}\"", key.GetValue("CrgMonitor"));
        Autostart.Enabled = false;
        Assert.False(Autostart.Enabled);
    }

    [Theory]
    [InlineData(0x02, true)]
    [InlineData(0x03, false)]
    public void Respects_a_program_switched_off_in_the_task_manager(byte state, bool starts)
    {
        Autostart.Enabled = true;
        using (var key = Registry.CurrentUser.CreateSubKey(Autostart.ApprovedKey)) key.SetValue("CrgMonitor", new byte[] { state, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 });
        Assert.Equal(starts, Autostart.Enabled);
        Autostart.Enabled = true;
        Assert.True(Autostart.Enabled);
    }
}
