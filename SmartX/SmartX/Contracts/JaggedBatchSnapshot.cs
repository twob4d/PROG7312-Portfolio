namespace SmartX.Contracts;

public record JaggedBatchSnapshot(
    int BatchCount,
    int[] BatchSizes,
    int RawValueCount,
    TelemetryPacketCollection<float> Packets,
    DateTimeOffset ProcessedAt)
{
    public bool IsPreview { get; init; }
}
