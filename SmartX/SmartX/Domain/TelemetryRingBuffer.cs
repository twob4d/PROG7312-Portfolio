namespace SmartX.Domain;

public sealed class TelemetryRingBuffer<T>(int capacity)
{
    private readonly T[] _items = new T[capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity))];
    private int _next;
    public int Count { get; private set; }
    public int Capacity => _items.Length;
    public void Add(T item)
    {
        _items[_next] = item;
        _next = (_next + 1) % Capacity;
        Count = Math.Min(Count + 1, Capacity);
    }
    public T[] ToArray()
    {
        var result = new T[Count];
        int start = Count == Capacity ? _next : 0;
        for (int i = 0; i < Count; i++) result[i] = _items[(start + i) % Capacity];
        return result;
    }
}
