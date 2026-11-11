using SmartX.Contracts;

namespace SmartX.Domain;

public static class TelemetryBatchProcessor
{
    public static TelemetryPacketCollection<float> Flatten(
        float[][] rawBatches,
        string metric)
    {
        var packets = new TelemetryPacketCollection<float>(rawBatches.Sum(batch => batch.Length));
        var timestamp = DateTimeOffset.UtcNow.AddHours(-rawBatches.Length);

        for (var batchIndex = 0; batchIndex < rawBatches.Length; batchIndex++)
        {
            float[] batch = rawBatches[batchIndex];

            for (var readingIndex = 0; readingIndex < batch.Length; readingIndex++)
            {
                packets.AddReading(
                    metric,
                    batch[readingIndex],
                    timestamp.AddSeconds(batchIndex * 3600 + readingIndex * 3600d / Math.Max(batch.Length, 1)));
            }
        }

        return packets;
    }
}
