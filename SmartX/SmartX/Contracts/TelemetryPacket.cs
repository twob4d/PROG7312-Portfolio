namespace SmartX.Contracts;

public record TelemetryPacket<T>(
    string Metric,
    T Value,
    DateTimeOffset Timestamp)
    where T : struct;
