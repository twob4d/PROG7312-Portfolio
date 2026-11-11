namespace SmartX.Contracts;

public sealed record DeviceConnectionEvent(long Sequence, Guid DeviceId, string DeviceName,
    string Level, string Message, DateTimeOffset Timestamp, int SignalStrength);
