namespace SmartX.Client.Models;

public record RadarDetection(Guid DeviceId, string DeviceName, string Level, string Message, DateTimeOffset Timestamp, int SignalStrength);
