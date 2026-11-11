using Microsoft.AspNetCore.Components;
using SmartX.Contracts;

namespace SmartX.Client.Components.Workspace;

public partial class DigitalTwinPanel
{
    [Parameter, EditorRequired] public DashboardSnapshot Snapshot { get; set; } = default!;
    [Parameter] public List<SensorDevice> Sensors { get; set; } = [];
    private bool FacilityAttention => Snapshot.OverThreshold || Sensors.Any(s => s.Status is "warning" or "offline");

    private string ColdRoomTemperature => Reading("Storage", "temperature")?.FloatValue?.ToString("0.0") ?? "-";
    private string ValveState => Reading("Hydroponics", "valve")?.BoolValue is bool active ? (active ? "Open" : "Closed") : "Awaiting packet";
    private string SolarPower => Reading("Rooftop", "power")?.IntValue?.ToString() ?? "-";
    private string HydroMoisture => Reading("Hydroponics", "moisture")?.FloatValue?.ToString("0.0") ?? "-";
    private DeviceTelemetry? Reading(string location, string metric) => Snapshot.DeviceReadings
        .Where(r => r.Metric == metric && Sensors.Any(s => s.Id == r.SensorId && s.Location.Contains(location, StringComparison.OrdinalIgnoreCase)))
        .OrderByDescending(r => r.Timestamp).FirstOrDefault();

    private int SensorCount(string location) => Sensors.Count(sensor =>
        sensor.Location.Contains(location, StringComparison.OrdinalIgnoreCase));
}
