namespace SmartX.Contracts;

public record TypedPacketDisplay(
    string GenericType,
    string Metric,
    string DisplayValue,
    DateTimeOffset Timestamp);
