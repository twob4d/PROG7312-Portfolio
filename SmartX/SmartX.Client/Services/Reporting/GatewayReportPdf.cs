using System.Globalization;
using SmartX.Client.Models;

namespace SmartX.Client.Services.Reporting;

public static class GatewayReportPdf
{
    public static byte[] Create(GatewayReportData data)
    {
        var report = new PdfReportDocument();
        report.Paragraph($"Generated: {data.GeneratedAt:yyyy-MM-dd HH:mm:ss zzz}\nTelemetry captured: {data.SnapshotAt:yyyy-MM-dd HH:mm:ss zzz}\nGateway: SXM-GW-01 | Seeded telemetry and simulated radar conditions.");
        report.Section("Gateway summary");
        report.Table(["Metric", "Current value"], [260, 247],
        [
            ["Connected devices", data.ConnectedDevices.ToString(CultureInfo.InvariantCulture)],
            ["Packets per minute", data.PacketsPerMinute.ToString(CultureInfo.InvariantCulture)],
            ["Mesh health", data.MeshHealth.ToString("0.0", CultureInfo.InvariantCulture) + "%"],
            ["Aggregate power", data.AggregatePower.ToString(CultureInfo.InvariantCulture) + " W"],
            ["Active radar faults", data.ActiveAlerts.ToString(CultureInfo.InvariantCulture)]
        ]);
        report.Section("Radar detections");
        if (data.Alerts.Length == 0)
            report.Paragraph("No radar detections recorded in this session.");
        else
            report.Table(["Time", "Device", "Detection"], [92, 165, 250],
                data.Alerts.Select(alert => new[]
                {
                    alert.Timestamp.ToLocalTime().ToString("HH:mm:ss"),
                    alert.DeviceName,
                    $"{(alert.Level == "critical" ? "OFFLINE" : alert.Level == "warning" ? "WARNING" : "RECOVERED")}\n{alert.Message}"
                }));
        report.Section("Registered devices");
        if (data.Devices.Length == 0)
            report.Paragraph("No devices registered.");
        else
            report.Table(["Device and MAC", "Category", "Location", "Signal", "Registry"], [160, 80, 130, 57, 80],
                data.Devices.Select(sensor => new[]
                {
                    sensor.Name + "\n" + sensor.MacAddress, sensor.Category, sensor.Location,
                    sensor.SignalStrength + "%", sensor.Status
                }));
        report.Paragraph("Registry status and baseline signal are separate from temporary radar faults.");
        report.Section("Recent telemetry");
        report.Table(["Captured", "Moisture", "Power", "Packets per min"], [150, 100, 100, 157],
            data.History.TakeLast(12).Select(point => new[]
            {
                point.Timestamp.ToLocalTime().ToString("HH:mm:ss"),
                point.Moisture.ToString("0.0", CultureInfo.InvariantCulture) + "%",
                point.Power + " W", point.PacketsPerMinute.ToString(CultureInfo.InvariantCulture)
            }));
        return report.Build();
    }
}
