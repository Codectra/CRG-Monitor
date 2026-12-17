namespace CrgMonitor.Core;

/// <summary>Fixed-size ring of recent values for the graphs. Index 0 is the oldest one.</summary>
public sealed class History(int capacity)
{
    private readonly double?[] _values = new double?[capacity];
    private int _next;

    public int Count { get; private set; }

    public void Add(double? value)
    {
        _values[_next] = value;
        _next = (_next + 1) % _values.Length;
        if (Count < _values.Length) Count++;
    }

    public double? this[int index] => _values[(_next - Count + index + _values.Length) % _values.Length];
}
