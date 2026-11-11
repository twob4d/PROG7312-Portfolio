namespace SmartX.Contracts;

public record TelemetryPoint(
    DateTimeOffset Timestamp,
    double Moisture,
    int Power,
    int PacketsPerMinute);
