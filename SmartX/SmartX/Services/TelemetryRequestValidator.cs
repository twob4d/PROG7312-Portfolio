using SmartX.Contracts;

namespace SmartX.Services;

public static class TelemetryRequestValidator
{
    public static string? Validate(TelemetryReadingRequest request, SensorDevice? sensor)
    {
        if (sensor is null) return "Sensor not found. Register it before sending telemetry.";
        if ((request.FloatValue.HasValue ? 1 : 0) + (request.IntValue.HasValue ? 1 : 0) + (request.BoolValue.HasValue ? 1 : 0) != 1)
            return "Supply exactly one floatValue, intValue or boolValue.";
        bool valid = sensor.Category switch
        {
            "Environment" => request.FloatValue is float f && float.IsFinite(f) &&
                (request.Metric == "moisture" && f is >= 0 and <= 100 || request.Metric == "temperature" && f is >= -80 and <= 150),
            "Power" => request.Metric == "power" && request.IntValue is >= 0 and <= 100_000,
            "Actuator" => request.Metric == (sensor.ControlMetric ?? "valve") && request.BoolValue.HasValue,
            "Security" => request.Metric == "motion" && request.BoolValue.HasValue,
            _ => false
        };
        return valid ? null : "The metric, payload type or value is not valid for this sensor category.";
    }
}
