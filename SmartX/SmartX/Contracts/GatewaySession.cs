namespace SmartX.Contracts;

public record GatewaySession(
    GatewayUser? User,
    string CsrfToken,
    bool FirebaseEnabled,
    bool ApiKeyEnabled,
    bool GuestEnabled,
    FirebaseWebConfiguration? FirebaseConfiguration);
