using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using SmartX.Contracts;

namespace SmartX.Services;

public sealed class SensorAttachmentService
{
    private readonly string _directory;
    private readonly IDataProtector _metadataProtector;
    private readonly EncryptedAttachmentStore _encryption;
    public SensorAttachmentService(IConfiguration configuration, AttachmentProtectionKeys keys, EncryptedAttachmentStore encryption)
    {
        _directory = Path.Combine(Path.GetFullPath(configuration["Storage:Path"] ?? "App_Data"), "attachments");
        Directory.CreateDirectory(_directory);
        _metadataProtector = keys.Provider.CreateProtector("SmartX.AttachmentMetadata.v1");
        _encryption = encryption;
    }

    public SensorAttachment[] List(Guid sensorId) => Directory.EnumerateFiles(_directory, "*.meta")
        .Select(path => ReadMetadata(path)).Where(file => file.SensorId == sensorId)
        .OrderByDescending(file => file.UploadedAt).ToArray();

    public SensorAttachment? Find(Guid sensorId, Guid id)
    {
        string path = Path.Combine(_directory, id.ToString("N") + ".meta");
        if (!File.Exists(path)) return null;
        var file = ReadMetadata(path);
        return file.SensorId == sensorId ? file : null;
    }

    private SensorAttachment ReadMetadata(string path) => JsonSerializer.Deserialize<SensorAttachment>(
        _metadataProtector.Unprotect(File.ReadAllBytes(path))) ?? throw new InvalidDataException("Invalid attachment metadata.");

    public async Task<SensorAttachment> AttachAsync(Guid sensorId, Stream input, string fileName, string contentType, CancellationToken token)
    {
        string name = Path.GetFileName(fileName.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(name) || name.Length > 180 || name.Any(char.IsControl))
            throw new InvalidDataException("File name must contain 1–180 printable characters.");
        Guid id = Guid.NewGuid();
        string path = Path.Combine(_directory, id.ToString("N") + ".bin");
        string metadataPath = Path.Combine(_directory, id.ToString("N") + ".meta");
        try
        {
            long size;
            await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                size = await _encryption.WriteAsync(id, input, output, token);
            var metadata = new SensorAttachment(id, sensorId, name, "application/octet-stream", size, DateTimeOffset.UtcNow);
            await File.WriteAllBytesAsync(metadataPath + ".tmp", _metadataProtector.Protect(JsonSerializer.SerializeToUtf8Bytes(metadata)), token);
            File.Move(metadataPath + ".tmp", metadataPath);
            return metadata;
        }
        catch
        {
            File.Delete(path);
            File.Delete(metadataPath + ".tmp");
            throw;
        }
    }

    public async Task CopyToAsync(SensorAttachment file, Stream destination, CancellationToken token)
    {
        await using var input = new FileStream(Path.Combine(_directory, file.Id.ToString("N") + ".bin"),
            FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
        await _encryption.ReadAsync(file, input, destination, token);
    }
}
