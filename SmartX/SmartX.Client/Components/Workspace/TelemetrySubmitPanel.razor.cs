using Microsoft.AspNetCore.Components;
using SmartX.Client.Services;
using SmartX.Contracts;

namespace SmartX.Client.Components.Workspace;

public partial class TelemetrySubmitPanel
{
    [Parameter] public List<SensorDevice> Sensors { get; set; } = [];
    [Parameter] public bool ReadOnly { get; set; }
    [Parameter] public EventCallback Submitted { get; set; }
    private Guid SensorId;
    private string Metric = "moisture";
    private double Value = 65;
    private bool State;
    private bool Busy;
    private string Status = "Typed readings are validated by the API. Submitted values override this device's simulation for five minutes.";
    private SensorDevice? Selected => Sensors.FirstOrDefault(s => s.Id == SensorId);
    protected override void OnParametersSet()
    {
        if (SensorId == Guid.Empty && Sensors.Count > 0) { SensorId = Sensors[0].Id; SelectMetric(); }
    }
    private void SelectMetric() => Metric = Selected?.Category switch { "Power" => "power", "Actuator" => Selected.ControlMetric ?? "valve", "Security" => "motion", _ => "moisture" };
    private async Task SendAsync()
    {
        if (ReadOnly || Busy || Selected is null) return;
        if (!double.IsFinite(Value) || (Selected.Category == "Power" && (Value != Math.Truncate(Value) || Value < 0 || Value > 100_000)))
        { Status = "Power requires a whole number between 0 and 100,000."; return; }
        TelemetryReadingRequest request = Selected.Category switch
        {
            "Power" => new(SensorId, Metric, IntValue: (int)Value),
            "Actuator" or "Security" => new(SensorId, Metric, BoolValue: State),
            _ => new(SensorId, Metric, FloatValue: (float)Value)
        };
        Busy = true;
        try { await Api.PostAsync("api/telemetry", request); await Submitted.InvokeAsync(); Status = "Reading accepted. The dashboard and facility now use this device's recorded value."; }
        catch (GatewayApiException exception) { Status = exception.Message; }
        finally { Busy = false; }
    }
}
