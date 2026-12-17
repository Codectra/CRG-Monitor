using System.Runtime.InteropServices;
using CrgMonitor.Core;
using CrgMonitor.TempService;

if (args.Contains("--once")) return TempPublisher.PrintOnce();
return TempPublisher.RunService();

/// <summary>Windows service that publishes temperatures once a second into read-only shared memory.</summary>
internal static unsafe class TempPublisher
{
    private const string ServiceName = "CrgMonitorTemp";
    private const int IntervalMs = 1000;

    private static readonly ManualResetEvent StopRequested = new(false);
    private static volatile bool s_reopen;
    private static nint s_service;

    public static int PrintOnce()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        using var cpuSensor = new CpuSensor();
        double? cpu = cpuSensor.Read(0);
        Console.WriteLine(cpu is double c ? $"CPU: {c:F1} °C" : $"CPU: {cpuSensor.Problem}");

        using var ramSensor = new RamSensor();
        if (ramSensor.Read(0) is null)
            Console.WriteLine($"RAM: no sensor found. {ramSensor.Problem}");
        foreach (byte address in ramSensor.Modules.Addresses)
            Console.WriteLine($"RAM module 0x{address:X2}: {ramSensor.Modules.Read(address):F1} °C");

        using var boardSensor = new BoardSensor();
        if (boardSensor.Read(0) is not { } board)
            Console.WriteLine($"Motherboard sensors: none found. {boardSensor.Problem}");
        else
            foreach (var (index, celsius) in board.Index())
            {
                byte source = boardSensor.Sources[index];
                string title = new SensorReading(SensorId.Board(index + 1), 0, BoardSensors.SourceName(source) ?? "").Title("Motherboard");
                Console.WriteLine(celsius is double b ? $"{title} = {b:F1} °C (kind 0x{source:X2})" : $"{title}: not a temperature (kind 0x{source:X2})");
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
        try { Publish(); }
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
                if (eventType == ServiceNative.ResumeAutomatic) s_reopen = true;
                return 0;
            case ServiceNative.ControlInterrogate:
                return 0;
            default:
                return 120; // ERROR_CALL_NOT_IMPLEMENTED
        }
    }

    private static void Publish()
    {
        // The system writes, signed-in users may only read.
        nint mapping = ServiceNative.WithSecurity("D:P(A;;GA;;;SY)(A;;GR;;;IU)",
            security => ServiceNative.CreateFileMappingW(-1, security, ServiceNative.PageReadWrite, 0, TemperatureFrame.Size, TemperatureFrame.SectionName));
        byte* view = mapping == 0 ? null : ServiceNative.MapViewOfFile(mapping, ServiceNative.FileMapWrite, 0, 0, TemperatureFrame.Size);
        if (view == null) throw new InvalidOperationException("Cannot create the shared memory.");
        var frame = new Span<byte>(view, TemperatureFrame.Size);

        using var cpu = new CpuSensor();
        using var ram = new RamSensor();
        using var board = new BoardSensor();
        do
        {
            if (s_reopen)
            {
                s_reopen = false;
                cpu.Reset();
                ram.Reset();
                board.Reset();
            }
            long now = Environment.TickCount64;
            var values = new Temperatures(cpu.Read(now), ram.Read(now), board.Read(now), ram.Modules.BySlot, board.Sources);
            TemperatureFrame.Write(frame, values, Environment.TickCount64);
        }
        while (!StopRequested.WaitOne(IntervalMs));
        TemperatureFrame.Write(frame, default, Environment.TickCount64);
    }

    private static void Report(uint state, uint exitCode) => ServiceNative.SetServiceStatus(s_service, new ServiceStatus
    {
        Type = ServiceNative.ServiceWin32OwnProcess,
        State = state,
        Accepted = state == ServiceNative.Running ? ServiceNative.AcceptStop | ServiceNative.AcceptShutdown | ServiceNative.AcceptPowerEvent : 0,
        Win32ExitCode = exitCode,
    });
}
