using System.Runtime.InteropServices;
using CrgMonitor.Core;
using CrgMonitor.TempService;

// A portable strip has no service and starts this program itself.
return args is [TemperatureFrame.ForStripArgument, var strip] ? StripReader.Run(strip, TempService.Open, TempService.IntervalMs) : TempService.RunService();

/// <summary>The part that talks to the service manager of Windows.</summary>
internal static unsafe class TempService
{
    private const string ServiceName = "CrgMonitorTemp";
    public const int IntervalMs = 1000;

    private static readonly ManualResetEvent StopRequested = new(false);
    private static volatile Publisher? s_publisher;
    private static nint s_service;

    public static Publisher Open() => new(TemperatureFrame.SectionName, new(), new(), new());

    public static int RunService()
    {
        fixed (char* name = ServiceName)
        {
            var table = stackalloc ServiceTableEntry[2];
            table[0] = new() { Name = name, Main = &ServiceMain };
            table[1] = default;
            if (ServiceNative.StartServiceCtrlDispatcherW(table)) return 0;
        }
        int error = Marshal.GetLastPInvokeError();
        Console.WriteLine("This is a Windows service. What it reads is shown under Report a problem in the menu of the strip.");
        return error;
    }

    [UnmanagedCallersOnly]
    private static void ServiceMain(uint count, char** arguments)
    {
        fixed (char* name = ServiceName) s_service = ServiceNative.RegisterServiceCtrlHandlerExW(name, &OnControl, 0);
        if (s_service == 0) return;
        Report(ServiceNative.Running, 0);
        uint exitCode = 0;
        try
        {
            using var publisher = Open();
            s_publisher = publisher;
            publisher.Run(StopRequested, IntervalMs);
        }
        catch { exitCode = 1067; } // ERROR_PROCESS_ABORTED makes Windows restart the service.
        Report(ServiceNative.Stopped, exitCode);
    }

    [UnmanagedCallersOnly]
    private static uint OnControl(uint control, uint eventType, nint data, nint context)
    {
        switch (control)
        {
            case ServiceNative.ControlStop or ServiceNative.ControlShutdown:
                StopRequested.Set();
                return 0;
            case ServiceNative.ControlPowerEvent:
                if (eventType == ServiceNative.ResumeAutomatic) s_publisher?.ReopenSensors();
                return 0;
            case ServiceNative.ControlInterrogate:
                return 0;
            default:
                return 120; // ERROR_CALL_NOT_IMPLEMENTED
        }
    }

    private static void Report(uint state, uint exitCode) => ServiceNative.SetServiceStatus(s_service, new ServiceStatus
    {
        Type = ServiceNative.ServiceWin32OwnProcess,
        State = state,
        Accepted = state == ServiceNative.Running ? ServiceNative.AcceptStop | ServiceNative.AcceptShutdown | ServiceNative.AcceptPowerEvent : 0,
        Win32ExitCode = exitCode,
    });
}
