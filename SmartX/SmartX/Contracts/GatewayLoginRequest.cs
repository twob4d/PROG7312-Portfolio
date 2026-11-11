namespace SmartX.Contracts;

public record GatewayLoginRequest(
    string Method,
    string? Email = null,
    string? Password = null,
    string? ApiKey = null,
    string? IdToken = null);
