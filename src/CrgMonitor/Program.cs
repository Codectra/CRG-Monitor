using CrgMonitor;
using CrgMonitor.Core;

AppDomain.CurrentDomain.UnhandledException += (_, e) => ErrorLog.Write((Exception)e.ExceptionObject);

if (args.Contains("--probe")) return Probe();
if (args.Contains(Updater.FindArgument)) return new Update().Find() ? 0 : 1;
if (args.Contains(Updater.CheckArgument)) return new Update().Check(MenuTexts.For(SettingsStore.Load().Language), Message.Tell, Message.Warn, Message.Ask, InstallUpdate);
if (args.Contains(Updater.InstallArgument)) return InstallUpdate();
if (args is [PortableTemperatures.StartArgument, var strip]) return TemperatureStart.Run(strip, MenuTexts.For(SettingsStore.Load().Language));
if (args.Contains("--quit") || args.Contains("--uninstall"))
{
    if (args.Contains("--uninstall")) Autostart.Enabled = false;
    nint running = Native.FindWindowW(StripWindow.ControllerClass, null);
    if (running != 0) Native.PostMessageW(running, Native.WM_CLOSE, 0, 0);
    return 0;
}

using var instance = new Mutex(true, PortableUpdate.InstanceName, out bool first);
if (!first && !AppData.IsPortable) return 0;

var settings = SettingsStore.Load();
if (AppData.IsPortable)
{
    var texts = MenuTexts.For(settings.Language);
    if (!first)
    {
        // The strip that is there can belong to an installed copy with other settings.
        Message.Warn(string.Format(texts.AlreadyRunning, texts.Exit));
        return 0;
    }
    if (!AppData.CanWrite(AppData.Folder)) Message.Warn(texts.CannotSave + "\n\n" + AppData.Folder);
}
if (args.Contains("--installed") && !settings.FirstRunDone)
{
    Autostart.Enabled = true;
    // The installer passes its language in the form of the settings file, for example language=sk.
    settings.Language = AppSettings.Parse(string.Join('\n', args)).Language;
    settings.FirstRunDone = true;
    SettingsStore.Save(settings);
}
StripWindow.Run(settings, new Updater());
return 0;

// Runs after a click, so unlike a daily check it has to say when it does not work.
static int InstallUpdate()
{
    var language = SettingsStore.Load().Language;
    try
    {
        new Update().Install(language);
        return 0;
    }
    catch (Exception e)
    {
        ErrorLog.Write(e);
        Message.Warn(MenuTexts.For(language).UpdateFailed);
        return 1;
    }
}


// Prints five readings, to compare them with Task Manager.
static int Probe()
{
    using var done = new CountdownEvent(5);
    using var sampler = new Sampler(1000, s =>
    {
        if (done.IsSet) return;
        Console.WriteLine($"CPU {s.CpuLoad:F1} % | GPU {s.GpuLoad:F1} % | RAM {s.RamLoad:F1} % | {string.Join(", ", s.Sensors.Select(r => $"{r.Id}{(r.Detail.Length > 0 ? $" [{r.Detail}]" : "")} {r.Celsius:F1}"))}");
        done.Signal();
    });
    done.Wait(10_000);
    return 0;
}
