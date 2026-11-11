namespace SmartX.Contracts;

public record SensorDevice(
    Guid Id,
    string Name,
    string MacAddress,
    string Location,
    string Category,
    string Status,
    int SignalStrength,
    DateTimeOffset LastSeen,
    string? ControlMetric = null);
