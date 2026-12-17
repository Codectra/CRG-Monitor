using CrgMonitor;
using CrgMonitor.Core;

AppDomain.CurrentDomain.UnhandledException += (_, e) => ErrorLog.Write((Exception)e.ExceptionObject);

if (args.Contains("--probe")) return Probe();
if (args.Contains(Updater.FindArgument)) return new Update().Find() ? 0 : 1;
if (args.Contains(Updater.InstallArgument)) return InstallUpdate();
if (args.Contains("--quit") || args.Contains("--uninstall"))
{
    if (args.Contains("--uninstall")) Autostart.Enabled = false;
    nint running = Native.FindWindowW(StripWindow.ControllerClass, null);
    if (running != 0) Native.PostMessageW(running, Native.WM_CLOSE, 0, 0);
    return 0;
}

using var instance = new Mutex(true, @"Local\CrgMonitor", out bool first);
if (!first) return 0;

var settings = SettingsStore.Load();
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
        Native.MessageBoxW(0, MenuTexts.For(language).UpdateFailed, "CRG Monitor", Native.MB_ICONWARNING | Native.MB_SETFOREGROUND);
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
