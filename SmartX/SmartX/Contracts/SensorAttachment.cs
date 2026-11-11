namespace SmartX.Contracts;

public record SensorAttachment(Guid Id, Guid SensorId, string FileName, string ContentType, long Size, DateTimeOffset UploadedAt);
