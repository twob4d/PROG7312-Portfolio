namespace SmartX.Contracts;

public record DashboardSnapshot(
    DashboardStats Stats,
    TelemetryPoint Latest,
    TelemetryPoint[] History,
    List<TypedPacketDisplay> TypedPackets,
    JaggedBatchSnapshot JaggedBatches,
    int AggregatePower,
    bool OverThreshold,
    DashboardAlert[] Alerts)
{
    public DeviceTelemetry[] DeviceReadings { get; init; } = [];
    public long AcceptedPackets { get; init; }
    public SensorDevice[] Devices { get; init; } = [];
    public DeviceConnectionEvent[] ConnectionEvents { get; init; } = [];
}
