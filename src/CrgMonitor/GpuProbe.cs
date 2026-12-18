using System.Diagnostics;
using CrgMonitor.Core;

namespace CrgMonitor;

/// <summary>
/// Reads GPU load and temperature straight from the Windows graphics kernel, the same source Task Manager uses.
/// Works for any vendor and needs no admin rights.
/// </summary>
internal sealed unsafe class GpuProbe : IDisposable
{
    private const int QueryRegistryInfo = 8, QuerySegmentSize = 3, QueryPerfData = 62;
    private const int StatisticsAdapter = 0, StatisticsNode = 5;
    private const int StatisticsSize = 808, ResultOffset = 24, NodeIdOffset = 800, MaxNodes = 64, NameLetters = 260;
    private const long RediscoverMs = 10_000, RecheckMs = 60_000;

    private sealed class Adapter(uint handle, uint luidLow, int luidHigh, int nodes, ulong memory, string name)
    {
        public readonly uint Handle = handle, LuidLow = luidLow;
        public readonly int LuidHigh = luidHigh;
        public readonly ulong Memory = memory;
        public readonly string Name = name;
        public readonly long[] RunningTime = new long[nodes];
        public long Timestamp;
    }

    private Adapter[] _adapters = [];
    private double?[] _loads = [];
    private int _primary;
    private long _nextDiscovery, _nextRecheck;
    private HashSet<(uint, int)> _seen = [];

    /// <summary>Forgets everything, for example after the PC wakes up.</summary>
    public void Reset()
    {
        foreach (var adapter in _adapters) Native.D3DKMTCloseAdapter(adapter.Handle);
        _adapters = [];
        _nextDiscovery = 0;
    }

    public void Dispose() => Reset();

    public (double? Load, double? Temperature, string? Name) Read()
    {
        // A graphics card can appear later than the integrated one, for example after its driver was installed.
        if (_adapters.Length > 0 && Environment.TickCount64 >= _nextRecheck && AdaptersChanged()) Reset();
        if (_adapters.Length == 0)
        {
            if (Environment.TickCount64 < _nextDiscovery) return default;
            _nextDiscovery = Environment.TickCount64 + RediscoverMs;
            _nextRecheck = Environment.TickCount64 + RecheckMs;
            Discover();
            if (_adapters.Length == 0) return default;
        }

        for (int i = 0; i < _adapters.Length; i++)
        {
            if (TryReadLoad(_adapters[i], out _loads[i])) continue;
            // The driver was restarted or the GPU is gone. Look for GPUs again, but not on every sample.
            Reset();
            _nextDiscovery = Environment.TickCount64 + RediscoverMs;
            return default;
        }
        int shown = LoadMath.PickGpu(_loads, _primary);
        var adapter = _adapters[shown];
        return (_loads[shown], ReadTemperature(adapter), adapter.Name.Length > 0 ? adapter.Name : null);
    }

    /// <summary>Names of the real graphics, first the one with the most memory of its own, as Discover picks the primary one.</summary>
    public static string[] Names()
    {
        var found = new List<(string Name, ulong Memory)>();
        byte* statistics = stackalloc byte[StatisticsSize];
        char* buffer = stackalloc char[4 * NameLetters];
        foreach (var info in Enumerate())
        {
            string? name = ReadName(info.Handle, buffer);
            bool real = name is { Length: > 0 }
                && QueryStatistics(statistics, StatisticsAdapter, info.LuidLow, info.LuidHigh, 0)
                && *(int*)(statistics + ResultOffset + 4) is > 0 and <= MaxNodes;
            if (real)
            {
                var size = new D3dSegmentSize();
                Query(info.Handle, QuerySegmentSize, &size, sizeof(D3dSegmentSize));
                found.Add((name!, size.DedicatedVideo));
            }
            Native.D3DKMTCloseAdapter(info.Handle);
        }
        return found.OrderByDescending(gpu => gpu.Memory).Select(gpu => gpu.Name).Distinct().ToArray();
    }

    /// <summary>Virtual display adapters and the software renderer have no readable name, real GPUs do.</summary>
    /// <param name="buffer">Room for four strings of <see cref="NameLetters"/>, the name is the first of them.</param>
    private static string? ReadName(uint handle, char* buffer)
    {
        if (!Query(handle, QueryRegistryInfo, buffer, 4 * NameLetters * sizeof(char))) return null;
        var text = new ReadOnlySpan<char>(buffer, NameLetters);
        int end = text.IndexOf('\0');
        return text[..(end < 0 ? NameLetters : end)].Trim().ToString();
    }

    private bool AdaptersChanged()
    {
        _nextRecheck = Environment.TickCount64 + RecheckMs;
        var infos = Enumerate();
        foreach (var info in infos) Native.D3DKMTCloseAdapter(info.Handle);
        return !_seen.SetEquals(infos.Select(info => (info.LuidLow, info.LuidHigh)));
    }

    /// <summary>Every handle has to be closed.</summary>
    private static D3dAdapterInfo[] Enumerate()
    {
        var request = new D3dEnumAdapters();
        if (Native.D3DKMTEnumAdapters2(ref request) != 0 || request.Count is 0 or > 64) return [];
        var infos = new D3dAdapterInfo[request.Count];
        fixed (D3dAdapterInfo* p = infos)
        {
            request.Adapters = p;
            if (Native.D3DKMTEnumAdapters2(ref request) != 0) return [];
        }
        return infos[..(int)Math.Min(request.Count, infos.Length)];
    }

    private void Discover()
    {
        var infos = Enumerate();
        _seen = infos.Select(info => (info.LuidLow, info.LuidHigh)).ToHashSet();
        var found = new List<Adapter>();
        byte* statistics = stackalloc byte[StatisticsSize];
        char* buffer = stackalloc char[4 * NameLetters];
        foreach (var info in infos)
        {
            string? name = ReadName(info.Handle, buffer);
            bool real = name is not null && QueryStatistics(statistics, StatisticsAdapter, info.LuidLow, info.LuidHigh, 0);
            int nodes = real ? *(int*)(statistics + ResultOffset + 4) : 0;
            if (nodes is <= 0 or > MaxNodes)
            {
                Native.D3DKMTCloseAdapter(info.Handle);
                continue;
            }
            var size = new D3dSegmentSize();
            Query(info.Handle, QuerySegmentSize, &size, sizeof(D3dSegmentSize));
            found.Add(new(info.Handle, info.LuidLow, info.LuidHigh, nodes, size.DedicatedVideo, name!));
        }

        _adapters = found.ToArray();
        _loads = new double?[_adapters.Length];
        _primary = 0;
        for (int i = 1; i < _adapters.Length; i++)
            if (_adapters[i].Memory > _adapters[_primary].Memory) _primary = i;
    }

    private static bool TryReadLoad(Adapter adapter, out double? load)
    {
        load = null;
        byte* statistics = stackalloc byte[StatisticsSize];
        long now = Stopwatch.GetTimestamp();
        double elapsed = adapter.Timestamp == 0 ? 0 : (now - adapter.Timestamp) * 1e7 / Stopwatch.Frequency;
        for (int node = 0; node < adapter.RunningTime.Length; node++)
        {
            if (!QueryStatistics(statistics, StatisticsNode, adapter.LuidLow, adapter.LuidHigh, node)) return false;
            long running = *(long*)(statistics + ResultOffset);
            double? nodeLoad = LoadMath.NodePercent(adapter.RunningTime[node], running, elapsed);
            if (nodeLoad is not null && (load is null || nodeLoad > load)) load = nodeLoad;
            adapter.RunningTime[node] = running;
        }
        adapter.Timestamp = now;
        return true;
    }

    private static double? ReadTemperature(Adapter adapter)
    {
        var perf = new D3dPerfData();
        if (!Query(adapter.Handle, QueryPerfData, &perf, sizeof(D3dPerfData))) return null;
        double celsius = perf.TemperatureDeciCelsius / 10.0;
        return celsius is > 0 and < 150 ? celsius : null;
    }

    private static bool Query(uint handle, int type, void* data, int size) =>
        Native.D3DKMTQueryAdapterInfo(new D3dQueryAdapterInfo { Handle = handle, Type = type, Data = data, DataSize = size }) == 0;

    private static bool QueryStatistics(byte* buffer, int type, uint luidLow, int luidHigh, int node)
    {
        new Span<byte>(buffer, StatisticsSize).Clear();
        *(int*)buffer = type;
        *(uint*)(buffer + 4) = luidLow;
        *(int*)(buffer + 8) = luidHigh;
        *(int*)(buffer + NodeIdOffset) = node;
        return Native.D3DKMTQueryStatistics(buffer) == 0;
    }
}
