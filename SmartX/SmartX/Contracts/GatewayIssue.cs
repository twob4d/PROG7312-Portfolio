namespace SmartX.Contracts;

public record GatewayIssue(
    Guid Id,
    string Title,
    string Status,
    DateTimeOffset CreatedAt);
