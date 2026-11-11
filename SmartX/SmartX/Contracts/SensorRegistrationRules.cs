using System.Text.RegularExpressions;

namespace SmartX.Contracts;

public static class SensorRegistrationRules
{
    public static string? Validate(CreateSensorRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 80)
            return "Device name must contain 1–80 characters.";
        if (string.IsNullOrWhiteSpace(request.Location) || request.Location.Trim().Length > 120)
            return "Deployment location must contain 1–120 characters.";
        try { DeploymentLocation.Parse(request.Location); }
        catch (ArgumentException exception) { return exception.Message; }
        if (!Regex.IsMatch(request.MacAddress?.Trim() ?? "", "^([0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}$"))
            return "Enter a valid MAC address.";
        if (!new[] { "Environment", "Power", "Actuator", "Security" }.Contains(request.Category))
            return "Choose a supported sensor category.";
        return null;
    }
}
