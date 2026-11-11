using SmartX.Contracts;

namespace SmartX.Client.Models;

public static class SensorIconClassifier
{
    public static string For(SensorDevice device)
    {
        string name = device.Name.ToLowerInvariant();
        if (name.Contains("solar")) return "solar";
        if (name.Contains("cold") || name.Contains("temperature")) return "temperature";
        if (device.ControlMetric == "pump" || name.Contains("pump")) return "pump";
        if (device.ControlMetric == "relay" || name.Contains("relay")) return "relay";
        if (name.Contains("valve") || device.Category == "Actuator") return "valve";
        if (name.Contains("grow") || name.Contains("bed")) return "grow";
        if (device.Category == "Power") return "power";
        if (device.Category == "Security") return "security";
        if (name.Contains("edge") || name.Contains("sensor")) return "sensor";
        if (name.Contains("reservoir") || name.Contains("moisture") || device.Category == "Environment") return "water";
        return "sensor";
    }
}
