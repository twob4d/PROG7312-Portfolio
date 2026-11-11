using System.Security.Cryptography;
using System.Text;
using SmartX.Contracts;

namespace SmartX.Services.Authentication;

public sealed class ApiKeyVerifier(IConfiguration configuration, IWebHostEnvironment environment)
{
    private readonly string? _key = configuration["Authentication:ApiKey:Key"]
        ?? (environment.IsDevelopment() ? "smartx-local-key" : null);
    public bool IsConfigured => !string.IsNullOrWhiteSpace(_key);

    public GatewayUser? Verify(string? suppliedKey)
    {
        if (!IsConfigured || suppliedKey is not { Length: > 0 and <= 512 }) return null;
        bool accepted = CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(suppliedKey)),
            SHA256.HashData(Encoding.UTF8.GetBytes(_key!)));
        string id = configuration["Authentication:ApiKey:GatewayId"] ?? "SXM-GW-01";
        return accepted ? new GatewayUser(id, "Gateway operator", "api-key") : null;
    }
}
