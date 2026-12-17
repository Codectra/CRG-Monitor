using System.Runtime.InteropServices;
using CrgMonitor.Core;
using CrgMonitor.TempService;

if (args.Contains("--once")) return TempService.PrintOnce();
return TempService.RunService();

/// <summary>The part that talks to the service manager of Windows, and the printout for trying the sensors.</summary>
internal static unsafe class TempService
{
    private const string ServiceName = "CrgMonitorTemp";
    private const int IntervalMs = 1000;

    private static readonly ManualResetEvent StopRequested = new(false);
    private static volatile Publisher? s_publisher;
    private static nint s_service;

    public static int PrintOnce()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine(Processor.Name);
        using var cpuSensor = new CpuSensor();
        double? cpu = cpuSensor.Read(0);
        Console.WriteLine(cpu is double c ? $"CPU: {c:F1} °C" : $"CPU: {cpuSensor.Problem}");

        using var ramSensor = new RamSensor();
        if (ramSensor.Read(0) is null)
            Console.WriteLine($"RAM: no sensor found. {ramSensor.Problem}");
        foreach (byte address in ramSensor.Modules.Addresses)
            Console.WriteLine($"RAM module 0x{address:X2}: {ramSensor.Modules.Read(address):F1} °C");

        using var boardSensor = new BoardSensor();
        var sensors = boardSensor.Read(0);
        if (boardSensor.ChipIds.Count > 0)
            Console.WriteLine($"Motherboard chip: {string.Join(", ", boardSensor.ChipIds.Select(id => $"0x{id:X4}"))}");
        if (sensors is not { } board)
            Console.WriteLine($"Motherboard sensors: none found. {boardSensor.Problem}");
        else
            foreach (var (index, celsius) in board.Index())
            {
                byte source = boardSensor.Sources[index];
                if (celsius is null && source == 0) continue;
                string title = new SensorReading(SensorId.Board(index + 1), 0, BoardSensors.SourceName(source) ?? "").Title("Motherboard");
                Console.WriteLine(celsius is double b ? $"{title} = {b:F1} °C (kind 0x{source:X2})" : $"{title}: no temperature (kind 0x{source:X2})");
            }
        return cpu is null ? 1 : 0;
    }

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
        Console.WriteLine("This is a Windows service. Use --once to try the sensors.");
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
            using var publisher = new Publisher(TemperatureFrame.SectionName, new(), new(), new());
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
