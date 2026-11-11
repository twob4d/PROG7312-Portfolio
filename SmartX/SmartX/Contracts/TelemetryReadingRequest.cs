namespace SmartX.Contracts;

public sealed record TelemetryReadingRequest(Guid SensorId, string Metric,
    float? FloatValue = null, int? IntValue = null, bool? BoolValue = null);
