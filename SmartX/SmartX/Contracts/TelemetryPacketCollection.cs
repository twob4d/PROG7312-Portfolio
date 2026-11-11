namespace SmartX.Contracts;

public sealed class TelemetryPacketCollection<T> : List<TelemetryPacket<T>>
    where T : struct
{
    public TelemetryPacketCollection() { }

    public TelemetryPacketCollection(int capacity) : base(capacity) { }

    public TelemetryPacketCollection(IEnumerable<TelemetryPacket<T>> packets)
        : base(packets) { }

    public void AddReading(string metric, T value, DateTimeOffset timestamp) =>
        Add(new TelemetryPacket<T>(metric, value, timestamp));

    public IReadOnlyList<TelemetryPacket<T>> ForMetric(string metric) =>
        this.Where(packet => string.Equals(packet.Metric, metric, StringComparison.OrdinalIgnoreCase)).ToList();

    public TelemetryPacket<T>? LatestOrDefault() => Count == 0 ? null : this[^1];
}
