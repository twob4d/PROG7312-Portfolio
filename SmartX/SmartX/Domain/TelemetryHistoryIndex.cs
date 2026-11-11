using SmartX.Contracts;

namespace SmartX.Domain;

/// <summary>Bounded, per-sensor AVL index. Keys include an arrival sequence so equal timestamps remain distinct.</summary>
public sealed class TelemetryHistoryIndex(int capacity)
{
    private sealed class Node(Key key, DeviceTelemetry reading)
    {
        public Key Key = key;
        public DeviceTelemetry Reading = reading;
        public Node? Left;
        public Node? Right;
        public int Height = 1;
        public int Size = 1;
    }

    private readonly record struct Key(long Ticks, long Sequence) : IComparable<Key>
    {
        public int CompareTo(Key other)
        {
            int time = Ticks.CompareTo(other.Ticks);
            return time != 0 ? time : Sequence.CompareTo(other.Sequence);
        }
    }

    private readonly object _sync = new();
    private readonly Dictionary<Guid, Node?> _roots = [];
    private readonly Queue<(Guid Sensor, Key Key)> _arrivalOrder = new();
    private long _sequence;

    public int Capacity { get; } = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));

    public void Add(DeviceTelemetry reading)
    {
        lock (_sync)
        {
            var key = new Key(reading.Timestamp.UtcTicks, ++_sequence);
            _roots[reading.SensorId] = Insert(_roots.GetValueOrDefault(reading.SensorId), key, reading);
            _arrivalOrder.Enqueue((reading.SensorId, key));
            if (_arrivalOrder.Count <= Capacity) return;
            var expired = _arrivalOrder.Dequeue();
            Node? root = Remove(_roots[expired.Sensor], expired.Key);
            if (root is null) _roots.Remove(expired.Sensor);
            else _roots[expired.Sensor] = root;
        }
    }

    public TelemetryHistoryResult Query(Guid sensorId, DateTimeOffset? from, DateTimeOffset? to, int limit)
    {
        if (limit is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(limit));
        if (from > to) throw new ArgumentException("Start must be before end.");
        lock (_sync)
        {
            Node? root = _roots.GetValueOrDefault(sensorId);
            var lower = new Key(from?.UtcTicks ?? long.MinValue, long.MinValue);
            var upper = new Key(to?.UtcTicks ?? long.MaxValue, long.MaxValue);
            int matches = CountAtMost(root, upper) - CountBefore(root, lower);
            var readings = new List<DeviceTelemetry>(Math.Min(limit, matches));
            CollectNewest(root, lower, upper, limit, readings);
            return new TelemetryHistoryResult(sensorId, matches, Size(root), readings.ToArray());
        }
    }

    private static int Height(Node? node) => node?.Height ?? 0;
    private static int Size(Node? node) => node?.Size ?? 0;
    private static void Update(Node node)
    {
        node.Height = 1 + Math.Max(Height(node.Left), Height(node.Right));
        node.Size = 1 + Size(node.Left) + Size(node.Right);
    }
    private static Node RotateLeft(Node root)
    {
        Node pivot = root.Right!;
        root.Right = pivot.Left;
        pivot.Left = root;
        Update(root);
        Update(pivot);
        return pivot;
    }
    private static Node RotateRight(Node root)
    {
        Node pivot = root.Left!;
        root.Left = pivot.Right;
        pivot.Right = root;
        Update(root);
        Update(pivot);
        return pivot;
    }
    private static Node Balance(Node node)
    {
        Update(node);
        int delta = Height(node.Left) - Height(node.Right);
        if (delta > 1)
        {
            if (Height(node.Left!.Left) < Height(node.Left.Right)) node.Left = RotateLeft(node.Left);
            return RotateRight(node);
        }
        if (delta < -1)
        {
            if (Height(node.Right!.Right) < Height(node.Right.Left)) node.Right = RotateRight(node.Right);
            return RotateLeft(node);
        }
        return node;
    }
    private static Node Insert(Node? node, Key key, DeviceTelemetry reading)
    {
        if (node is null) return new Node(key, reading);
        if (key.CompareTo(node.Key) < 0) node.Left = Insert(node.Left, key, reading);
        else node.Right = Insert(node.Right, key, reading);
        return Balance(node);
    }
    private static Node? Remove(Node? node, Key key)
    {
        if (node is null) return null;
        int compare = key.CompareTo(node.Key);
        if (compare < 0) node.Left = Remove(node.Left, key);
        else if (compare > 0) node.Right = Remove(node.Right, key);
        else
        {
            if (node.Left is null) return node.Right;
            if (node.Right is null) return node.Left;
            Node successor = node.Right;
            while (successor.Left is not null) successor = successor.Left;
            node.Key = successor.Key;
            node.Reading = successor.Reading;
            node.Right = Remove(node.Right, successor.Key);
        }
        return Balance(node);
    }
    private static int CountBefore(Node? node, Key key)
    {
        if (node is null) return 0;
        return node.Key.CompareTo(key) >= 0 ? CountBefore(node.Left, key)
            : Size(node.Left) + 1 + CountBefore(node.Right, key);
    }
    private static int CountAtMost(Node? node, Key key)
    {
        if (node is null) return 0;
        return node.Key.CompareTo(key) > 0 ? CountAtMost(node.Left, key)
            : Size(node.Left) + 1 + CountAtMost(node.Right, key);
    }
    private static void CollectNewest(Node? node, Key lower, Key upper, int limit, List<DeviceTelemetry> results)
    {
        if (node is null || results.Count == limit) return;
        if (node.Key.CompareTo(lower) < 0) { CollectNewest(node.Right, lower, upper, limit, results); return; }
        if (node.Key.CompareTo(upper) > 0) { CollectNewest(node.Left, lower, upper, limit, results); return; }
        CollectNewest(node.Right, lower, upper, limit, results);
        if (results.Count < limit) results.Add(node.Reading);
        CollectNewest(node.Left, lower, upper, limit, results);
    }
}
