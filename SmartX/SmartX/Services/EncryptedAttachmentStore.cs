using System.Buffers.Binary;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using SmartX.Contracts;

namespace SmartX.Services;

public sealed class EncryptedAttachmentStore(AttachmentProtectionKeys keys)
{
    public const int ChunkSize = 64 * 1024;
    public const long MaximumSize = 5_000_000;

    public async Task<long> WriteAsync(Guid id, Stream input, Stream output, CancellationToken token)
    {
        byte[] buffer = new byte[ChunkSize];
        byte[] header = new byte[4];
        long total = 0;
        int index = 0;
        try
        {
            int count;
            while ((count = await input.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, token)) != 0)
            {
                total += count;
                if (total > MaximumSize) throw new InvalidDataException("Files must be smaller than 5 MB.");
                byte[] plain = buffer.AsSpan(0, count).ToArray();
                byte[] encrypted;
                try { encrypted = ChunkProtector(id, index++).Protect(plain); }
                finally { CryptographicOperations.ZeroMemory(plain); }
                BinaryPrimitives.WriteInt32LittleEndian(header, encrypted.Length);
                await output.WriteAsync(header, token);
                await output.WriteAsync(encrypted, token);
            }
            if (total == 0) throw new InvalidDataException("Choose a non-empty file.");
            return total;
        }
        finally { CryptographicOperations.ZeroMemory(buffer); }
    }

    public async Task ReadAsync(SensorAttachment metadata, Stream input, Stream output, CancellationToken token)
    {
        byte[] header = new byte[4];
        long total = 0;
        int index = 0;
        while (total < metadata.Size)
        {
            await input.ReadExactlyAsync(header, token);
            int length = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (length is < 1 or > ChunkSize + 1024) throw new CryptographicException("Invalid encrypted chunk.");
            byte[] encrypted = new byte[length];
            await input.ReadExactlyAsync(encrypted, token);
            byte[] plain = ChunkProtector(metadata.Id, index++).Unprotect(encrypted);
            try
            {
                int expected = (int)Math.Min(ChunkSize, metadata.Size - total);
                if (plain.Length != expected) throw new CryptographicException("Attachment length mismatch.");
                await output.WriteAsync(plain, token);
                total += plain.Length;
            }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        if (input.ReadByte() != -1) throw new CryptographicException("Unexpected attachment content.");
    }

    private IDataProtector ChunkProtector(Guid id, int index) => keys.Provider.CreateProtector(
        "SmartX.Attachments.v1", id.ToString("N"), index.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
