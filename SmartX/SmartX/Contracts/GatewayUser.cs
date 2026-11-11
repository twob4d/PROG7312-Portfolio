namespace SmartX.Contracts;

public record GatewayUser(string Id, string DisplayName, string Method)
{
    public bool IsGuest => Method == "guest";
}
