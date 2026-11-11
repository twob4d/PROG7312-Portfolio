using SmartX.Contracts;

namespace SmartX.Client.Models;

public record GatewayReportData(
    DateTimeOffset GeneratedAt,
    DateTimeOffset SnapshotAt,
    int ConnectedDevices,
    int PacketsPerMinute,
    double MeshHealth,
    int AggregatePower,
    int ActiveAlerts,
    SensorDevice[] Devices,
    RadarDetection[] Alerts,
    TelemetryPoint[] History);
