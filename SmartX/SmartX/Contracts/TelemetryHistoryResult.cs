namespace SmartX.Contracts;

public sealed record TelemetryHistoryResult(Guid SensorId, int TotalMatches, int RetainedReadings,
    DeviceTelemetry[] Readings);
