using System.Globalization;
using System.Diagnostics;
using Microsoft.AspNetCore.Components;
using SmartX.Client.Models;
using SmartX.Client.Services;
using SmartX.Contracts;

namespace SmartX.Client.Components.Workspace;

public partial class SignalRadar
{
    [Parameter, EditorRequired] public DashboardSnapshot Snapshot { get; set; } = default!;
    [Parameter] public List<SensorDevice> Sensors { get; set; } = [];
    [Parameter] public DateTime LastSync { get; set; }
    [Parameter] public bool Active { get; set; }
    [Parameter, EditorRequired] public RadarSimulation Simulation { get; set; } = default!;
    [Parameter] public EventCallback DetectionsChanged { get; set; }
    private readonly CancellationTokenSource Lifetime = new();
    private Task? SweepLoop;
    private RadarDetection? CurrentDetection;
    private double ActiveSeconds;
    private double ColourUntil;
    private double AlertUntil;
    private string RadarColour = "healthy";
    private string SweepStyle => string.Create(CultureInfo.InvariantCulture, $"transform:rotate({Simulation.Rotation:0.###}deg)");
    private Guid? SelectedId;
    private SensorDevice? Selected
    {
        get
        {
            SensorDevice? source = Sensors.FirstOrDefault(sensor => sensor.Id == SelectedId) ?? Sensors.FirstOrDefault();
            return source is null ? null : Simulation.Reading(source);
        }
    }

    protected override void OnParametersSet()
    {
        if (!Active)
        {
            CurrentDetection = null;
            RadarColour = "healthy";
        }
    }

    protected override void OnInitialized() => SweepLoop = RunSweepAsync();

    private async Task RunSweepAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        var clock = Stopwatch.StartNew();
        double previous = clock.Elapsed.TotalSeconds;
        try
        {
            while (await timer.WaitForNextTickAsync(Lifetime.Token))
            {
                double elapsed = clock.Elapsed.TotalSeconds;
                double step = Math.Min(.25, elapsed - previous);
                previous = elapsed;
                if (!Active) continue;
                await InvokeAsync(async () =>
                {
                    if (Lifetime.IsCancellationRequested) return;
                    ActiveSeconds += step;
                    IReadOnlyList<RadarDetection> detections = Simulation.Advance(step, DateTimeOffset.Now);
                    foreach (RadarDetection detection in detections)
                    {
                        CurrentDetection = detection;
                        RadarColour = detection.Level;
                        ColourUntil = ActiveSeconds + 1.5;
                        AlertUntil = ActiveSeconds + 4;
                    }
                    if (ActiveSeconds >= ColourUntil) RadarColour = "healthy";
                    if (ActiveSeconds >= AlertUntil) CurrentDetection = null;
                    if (detections.Count > 0) await DetectionsChanged.InvokeAsync();
                    StateHasChanged();
                });
            }
        }
        catch (OperationCanceledException) { }
    }

    public async ValueTask DisposeAsync()
    {
        Lifetime.Cancel();
        if (SweepLoop is not null) await SweepLoop;
        Lifetime.Dispose();
    }

    private static string SignalState(SensorDevice sensor) =>
        sensor.Status.Equals("offline", StringComparison.OrdinalIgnoreCase) ? "critical" :
        sensor.SignalStrength < 65 || sensor.Status.Equals("warning", StringComparison.OrdinalIgnoreCase) ? "warning" : "healthy";

    private string Position(SensorDevice sensor, int index)
    {
        double angle = (index * 360.0 / Math.Max(1, Sensors.Count) - 90) * Math.PI / 180;
        double radius = 19 + (100 - Math.Clamp(sensor.SignalStrength, 0, 100)) * .24;
        double x = 50 + Math.Cos(angle) * radius;
        double y = 50 + Math.Sin(angle) * radius;
        return string.Create(CultureInfo.InvariantCulture, $"left:{x:0.##}%;top:{y:0.##}%;");
    }
}
