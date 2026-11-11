namespace SmartX.Contracts;

public sealed record DeviceTelemetry(Guid SensorId, string Metric, DateTimeOffset Timestamp,
    float? FloatValue, int? IntValue, bool? BoolValue)
{
    public string DisplayValue => FloatValue is float f ? $"{f:0.0}{(Metric == "temperature" ? " °C" : "%")}"
        : IntValue is int i ? $"{i} W" : BoolValue is bool b ? (b ? "Active" : "Inactive") : "No reading";
}
