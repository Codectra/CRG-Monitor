using System.Security.AccessControl;
using System.Security.Principal;
using CrgMonitor;
using Microsoft.Win32;

/// <summary>The copy from the .zip, which keeps everything in its own folder.</summary>
public sealed class PortableTests : IDisposable
{
    private static readonly string Startup = Path.Combine(TestSetup.Folder, "Startup");
    private static readonly string Link = Path.Combine(Startup, "CRG Monitor Portable.lnk");

    public PortableTests()
    {
        Dispose();
        Directory.CreateDirectory(Startup);
        Autostart.StartupFolder = Startup;
        AppData.IsPortable = true;
    }

    public void Dispose()
    {
        AppData.IsPortable = false;
        if (Directory.Exists(TestSetup.Folder)) Directory.Delete(TestSetup.Folder, recursive: true);
        Registry.CurrentUser.DeleteSubKeyTree(TestSetup.AutostartKey, throwOnMissingSubKey: false);
    }

    [Theory]
    [InlineData(@"E:\Tools\CrgMonitorPortable.exe", true)]
    [InlineData(@"E:\Tools\crgmonitorportable (2).exe", true)]
    [InlineData(@"C:\Program Files\CRG Monitor\CrgMonitor.exe", false)]
    [InlineData(@"E:\Portable\CrgMonitor.exe", false)] // the folder says nothing about the program
    [InlineData(null, false)]
    public void The_name_of_the_program_says_that_it_is_portable(string? program, bool portable) =>
        Assert.Equal(portable, AppData.IsPortableName(program));

    [Fact]
    public void A_portable_copy_keeps_its_data_next_to_itself()
    {
        Assert.Equal(@"E:\Tools\data", AppData.FolderOf(@"E:\Tools\CrgMonitorPortable.exe", custom: null));
        Assert.Equal(@"E:\data", AppData.FolderOf(@"E:\CrgMonitorPortable.exe", custom: null));
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrgMonitor");
        Assert.Equal(installed, AppData.FolderOf(@"C:\Program Files\CRG Monitor\CrgMonitor.exe", custom: null));
        Assert.Equal(installed, AppData.FolderOf(@"C:\Program Files\CRG Monitor\CrgMonitor.exe", custom: ""));
        Assert.Equal(@"D:\Test", AppData.FolderOf(@"E:\Tools\CrgMonitorPortable.exe", custom: @"D:\Test"));
    }

    [Fact]
    public void A_folder_that_can_be_written_to_stays_as_it_was()
    {
        string folder = Path.Combine(TestSetup.Folder, "new", "data");
        Assert.True(AppData.CanWrite(folder));
        Assert.Empty(Directory.GetFileSystemEntries(folder));
    }

    [Fact]
    public void A_read_only_folder_is_noticed()
    {
        var folder = Directory.CreateDirectory(Path.Combine(TestSetup.Folder, "read only"));
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories, AccessControlType.Deny);
        var rights = folder.GetAccessControl();
        rights.AddAccessRule(rule);
        folder.SetAccessControl(rights);
        try
        {
            Assert.False(AppData.CanWrite(folder.FullName)); // data is there, but it is read-only
            Assert.False(AppData.CanWrite(Path.Combine(folder.FullName, "data"))); // it cannot even be created
        }
        finally
        {
            rights.RemoveAccessRule(rule);
            folder.SetAccessControl(rights);
        }
    }

    [Fact]
    public void Starts_with_windows_by_a_shortcut_and_writes_nothing_to_the_registry()
    {
        Assert.False(Autostart.Enabled);
        Autostart.Enabled = true;
        Assert.True(Autostart.Enabled);
        Assert.Equal(Environment.ProcessPath, Shortcut.ReadTarget(Link), ignoreCase: true);
        Assert.Null(Registry.CurrentUser.OpenSubKey(TestSetup.AutostartKey));
        Autostart.Enabled = false;
        Assert.False(Autostart.Enabled);
        Assert.Empty(Directory.GetFileSystemEntries(Startup));
        Autostart.Enabled = false; // nothing to delete any more
    }

    [Fact]
    public void Leaves_the_start_of_the_installed_copy_alone()
    {
        AppData.IsPortable = false;
        Autostart.Enabled = true;
        AppData.IsPortable = true;
        Assert.False(Autostart.Enabled);
        Autostart.Enabled = true;
        Autostart.Enabled = false;
        AppData.IsPortable = false;
        Assert.True(Autostart.Enabled);
        Autostart.Enabled = false;
    }

    /// <summary>After the folder was moved, the menu must not claim that the program starts with Windows.</summary>
    [Fact]
    public void A_shortcut_to_another_place_counts_as_off_and_can_be_replaced()
    {
        Shortcut.Create(Link, @"E:\Old place\CrgMonitorPortable.exe");
        Assert.Equal(@"E:\Old place\CrgMonitorPortable.exe", Shortcut.ReadTarget(Link));
        Assert.False(Autostart.Enabled);
        Autostart.Enabled = true;
        Assert.True(Autostart.Enabled);
    }

    [Theory]
    [InlineData(0x02, true)]
    [InlineData(0x03, false)]
    public void Respects_a_shortcut_switched_off_in_the_task_manager(byte state, bool starts)
    {
        Autostart.Enabled = true;
        using (var key = Registry.CurrentUser.CreateSubKey(Autostart.ApprovedFolderKey)) key.SetValue("CRG Monitor Portable.lnk", new byte[] { state, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 });
        Assert.Equal(starts, Autostart.Enabled);
        Autostart.Enabled = true;
        Assert.True(Autostart.Enabled);
    }

    [Fact]
    public void A_damaged_or_missing_shortcut_leads_nowhere()
    {
        Assert.Null(Shortcut.ReadTarget(Link));
        File.WriteAllText(Link, "not a shortcut");
        Assert.Null(Shortcut.ReadTarget(Link));
        Assert.False(Autostart.Enabled);
    }

    [Fact]
    public void A_shortcut_that_cannot_be_saved_is_reported() =>
        Assert.ThrowsAny<IOException>(() => Shortcut.Create(Path.Combine(TestSetup.Folder, "missing", "a.lnk"), @"E:\CrgMonitorPortable.exe"));

    /// <summary>The names, the folder and the steps in the readme have to be the ones the program uses.</summary>
    [Fact]
    public void The_readme_in_the_zip_matches_the_program()
    {
        string readme = File.ReadAllText(Path.Combine(Repository.Folder, "installer", "portable-readme.txt"));
        foreach (string text in (string[])["CrgMonitorPortable.exe", @"data\settings.ini", "CRG Monitor Portable.lnk", "shell:startup", "PawnIO", "https://github.com/Codectra/CRG-Monitor/releases/latest"])
            Assert.Contains(text, readme);
        Assert.Contains(MenuTexts.For(Language.English).Autostart, readme);
        Assert.Contains(MenuTexts.For(Language.English).AdminTemperatures, readme);
        Assert.Contains($"\"{MenuTexts.For(Language.English).CheckNow}\"", readme);
        Assert.Contains($"\"{Path.GetFileName(Path.GetDirectoryName(PortableTemperatures.Reader))}\"", readme);
        Assert.Contains(MenuTexts.For(Language.English).Exit, readme);
    }
}
