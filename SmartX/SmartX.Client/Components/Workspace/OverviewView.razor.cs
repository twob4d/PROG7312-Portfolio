using System.Globalization;
using Microsoft.AspNetCore.Components;
using SmartX.Client.Models;
using SmartX.Client.Services;
using SmartX.Client.Services.Reporting;
using Microsoft.JSInterop;
using SmartX.Contracts;

namespace SmartX.Client.Components.Workspace;

public partial class OverviewView
{
    [Inject] private GatewayApi Api { get; set; } = default!;
    [Inject] private ReportDownloadService Reports { get; set; } = default!;
    [Parameter, EditorRequired] public DashboardSnapshot Snapshot { get; set; } = default!;
    [Parameter] public List<SensorDevice> Sensors { get; set; } = [];
    [Parameter] public DateTime LastSync { get; set; }
    [Parameter] public bool ReadOnly { get; set; }
    [Parameter] public IReadOnlyList<RadarDetection> RadarAlerts { get; set; } = [];
    [Parameter] public int RadarActiveAlerts { get; set; }
    [Parameter] public EventCallback RegisterRequested { get; set; }
    [Parameter] public EventCallback MonitoringRequested { get; set; }
    [Parameter] public EventCallback FacilityRequested { get; set; }
    [Parameter] public EventCallback<string> NoticeRequested { get; set; }
    [Parameter] public EventCallback RefreshRequested { get; set; }
    private TelemetryMetric SelectedMetric = TelemetryMetric.Moisture;
    private bool Exporting;

    private string ActiveAlertSeverity => Sensors.Any(sensor => sensor.Status == "offline") ? "critical"
        : Sensors.Any(sensor => sensor.Status == "warning") ? "warning" : "healthy";

    private async Task ReportIssue()
    {
        try
        {
            await Api.PostAsync("api/issues", new IssueRequest("Operator-reported telemetry anomaly"));
            await RefreshRequested.InvokeAsync();
            await NoticeRequested.InvokeAsync("Issue reported to the gateway.");
        }
        catch (GatewayApiException exception) { await NoticeRequested.InvokeAsync(exception.Message); }
    }

    private async Task ExportReport()
    {
        if (Exporting) return;
        Exporting = true;
        try
        {
            var data = new GatewayReportData(
                DateTimeOffset.Now, Snapshot.Latest.Timestamp.ToLocalTime(),
                Snapshot.Stats.Connected, Snapshot.Stats.PacketsPerMinute,
                Snapshot.Stats.MeshHealth, Snapshot.AggregatePower, RadarActiveAlerts,
                Sensors.ToArray(), RadarAlerts.ToArray(), Snapshot.History.ToArray());
            await Reports.DownloadAsync(data);
            await NoticeRequested.InvokeAsync("PDF report prepared. Check your browser downloads.");
        }
        catch (Exception exception) when (exception is JSException or TaskCanceledException or InvalidOperationException)
        {
            await NoticeRequested.InvokeAsync("The PDF download could not start. Please try again.");
        }
        finally { Exporting = false; }
    }

    private static string RadarAlertTitle(RadarDetection alert) => alert.Level switch
    {
        "critical" => "Device offline",
        "warning" => "Weak signal detected",
        _ => "Signal recovered"
    };

    private static string RadarAlertValue(RadarDetection alert) => alert.Level switch
    {
        "critical" => "Offline",
        "warning" => $"{alert.SignalStrength}%",
        _ => "Online"
    };

    private string SensorValue(SensorDevice sensor, int index) =>
        Snapshot.DeviceReadings.FirstOrDefault(r => r.SensorId == sensor.Id)?.DisplayValue ?? "Awaiting packet";
    private double MetricMaximum => SelectedMetric == TelemetryMetric.Moisture ? 100
        : Math.Max(100, Math.Ceiling(Snapshot.History.Select(MetricValue).DefaultIfEmpty(0).Max() / 100) * 100);
    private IEnumerable<string> ChartTimes => Enumerable.Range(0, 6).Select(i =>
        Snapshot.History.Length == 0 ? "-" : Snapshot.History[(Snapshot.History.Length - 1) * i / 5].Timestamp.ToLocalTime().ToString("HH:mm:ss"));
    private double MetricValue(TelemetryPoint point) => SelectedMetric switch { TelemetryMetric.Moisture => point.Moisture, TelemetryMetric.Power => point.Power, _ => point.PacketsPerMinute };
    private string CurrentMetricValue => MetricValue(Snapshot.History.Last()).ToString(SelectedMetric == TelemetryMetric.Moisture ? "0.0" : "0");
    private string MetricUnit => SelectedMetric switch { TelemetryMetric.Moisture => "%", TelemetryMetric.Power => " W", _ => " per minute" };
    private string ChartLinePath => BuildChartPath(includeArea: false);
    private string ChartAreaPath => BuildChartPath(includeArea: true);

    private string BuildChartPath(bool includeArea)
    {
        const double width = 720;
        const double top = 10;
        const double bottom = 210;
        double step = width / Math.Max(Snapshot.History.Length - 1, 1);
        string line = string.Join(" ", Snapshot.History.Select((point, index) =>
        {
            double x = index * step;
            double y = bottom - Math.Min(MetricValue(point) / MetricMaximum, 1) * (bottom - top);
            return $"{(index == 0 ? "M" : "L")}{x.ToString("0.0", CultureInfo.InvariantCulture)} {y.ToString("0.0", CultureInfo.InvariantCulture)}";
        }));
        return includeArea ? $"{line} L{width} {bottom} L0 {bottom} Z" : line;
    }
}
