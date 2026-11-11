namespace SmartX.Client.Models;

public sealed record UploadedFile(string FileName, string Extension, string SensorName, double SizeKilobytes, DateTime UploadedAt);
